using System.Collections.Generic;
using System.Threading;
using EmpireAtWar.Battle.Economy;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.Ships;
using EmpireAtWar.Battle.Entities.SpaceStations;
using EmpireAtWar.Battle.Players;
using EmpireAtWar.Core;
using Unity.Profiling;
using UnityEngine;
using EmpireAtWar.Lifecycle;
using EmpireAtWar.Platform.Assets;

namespace EmpireAtWar.Battle.Entities.Squadrons
{
    /// <summary>
    /// Reuses destroyed squadrons instead of building a new squadron context per launch, which costs several
    /// milliseconds. Owner and type change the installed bindings, so squadrons are pooled per owner and type.
    /// Despawned squadrons are destroyed with the battle scene. Regular squadrons are built while the battle
    /// loads; types launched by many hangars get more.
    /// </summary>
    public sealed class SquadronPool : ISquadronSpawner, ISquadronPrewarmer, IInitializable, ITickable, ILateDisposable
    {
        // How long a destroyed squadron's wrecks and explosions stay in the battle before it is despawned.
        private const float DEATH_PRESENTATION_SECONDS = 6f;
        // Buildable squadrons come from production rather than a hangar bay.
        private const int BUILDABLE_PREWARM = 2;
        private const int MAX_PREWARM_PER_TYPE = 12;
        // Far below the battle plane: prewarmed squadrons are stowed in the frame they are built.
        private static readonly Vector3 PREWARM_POSITION = new Vector3(0f, -10000f, 0f);
        private static readonly ProfilerMarker INITIALIZE_MARKER = new ProfilerMarker("SquadronPool.Initialize");
        private static readonly ProfilerMarker COUNT_PREWARM_MARKER = new ProfilerMarker("SquadronPool.CountPrewarm");
        private static readonly ProfilerMarker PREWARM_ITEM_MARKER = new ProfilerMarker("SquadronPool.PrewarmItem");

        private readonly SquadronFactory _factory;
        private readonly PlayerSlot _owner;
        private readonly FactionCatalog _factions;
        private readonly UnitCatalog _units;
        private readonly IAssetService _assetService;
        private readonly IPlayerRegistry _playerRegistry;
        private readonly Dictionary<(PlayerId, SquadronType), List<Squadron>> _despawned =
            new Dictionary<(PlayerId, SquadronType), List<Squadron>>();
        private readonly List<DyingSquadron> _dying = new List<DyingSquadron>();
        // Squadrons built ahead per type: the fleet step builds only what the station step has not.
        private readonly Dictionary<SquadronType, int> _prewarmed = new Dictionary<SquadronType, int>();
        // The player's scope can close while a prewarm waits for its next frame: simulation restart, AI takeover.
        private bool _isDisposed;

        public SquadronPool(SquadronFactory factory, PlayerSlot owner, FactionCatalog factions, UnitCatalog units,
            IAssetService assetService, IPlayerRegistry playerRegistry)
        {
            _factory = factory;
            _owner = owner;
            _factions = factions;
            _units = units;
            _assetService = assetService;
            _playerRegistry = playerRegistry;
        }

        public void Initialize()
        {
            using (INITIALIZE_MARKER.Auto())
                _playerRegistry.RegisterSquadronPrewarmer(_owner.Id, this);
        }

        public void LateDispose()
        {
            _isDisposed = true;
            _playerRegistry.UnregisterSquadronPrewarmer(_owner.Id);
        }

        public Awaitable PrewarmStationAsync(FrameBudget budget, CancellationToken cancellationToken) =>
            PrewarmAsync(CountStation(), budget, cancellationToken);

        public Awaitable PrewarmFleetAsync(FrameBudget budget, CancellationToken cancellationToken) =>
            PrewarmAsync(CountPrewarm(), budget, cancellationToken);

        private async Awaitable PrewarmAsync(Dictionary<SquadronType, int> counts, FrameBudget budget,
            CancellationToken cancellationToken)
        {
            using (IEnumerator<Squadron> prewarm = CreatePrewarmed(counts, cancellationToken).GetEnumerator())
            {
                while (!_isDisposed && prewarm.MoveNext())
                {
                    if (!budget.IsSpent) continue;
                    await Awaitable.NextFrameAsync(cancellationToken);
                    budget.Restart();
                }
            }
        }

        private IEnumerable<Squadron> CreatePrewarmed(Dictionary<SquadronType, int> counts,
            CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            foreach (KeyValuePair<SquadronType, int> prewarm in counts)
            {
                SquadronType squadronType = prewarm.Key;
                int count = Mathf.Min(prewarm.Value, MAX_PREWARM_PER_TYPE);
                (PlayerId, SquadronType) key = (_owner.Id, squadronType);
                if (!_despawned.TryGetValue(key, out List<Squadron> squadrons))
                {
                    squadrons = new List<Squadron>(count);
                    _despawned.Add(key, squadrons);
                }

                _prewarmed.TryGetValue(squadronType, out int built);
                for (int index = built; index < count; index++)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    Squadron squadron;
                    using (PREWARM_ITEM_MARKER.Auto())
                    {
                        squadron = _factory.Create(_owner.Id, squadronType, PREWARM_POSITION, Quaternion.identity);
                        squadron.Stow();
                        squadrons.Add(squadron);
                        _prewarmed[squadronType] = index + 1;
                    }
                    yield return squadron;
                }
            }
        }

        public Squadron Spawn(PlayerId owner, SquadronType squadronType, Vector3 position, Quaternion rotation)
        {
            (PlayerId, SquadronType) key = (owner, squadronType);
            Squadron squadron;
            if (TryTakeDespawned(key, out squadron))
            {
                squadron.Respawn(position, rotation);
            }
            else
            {
                squadron = _factory.Create(owner, squadronType, position, rotation);
            }

            // Respawning drops the previous life's listeners, so every life is watched anew.
            squadron.Released += () => HandleReleased(squadron, key);
            return squadron;
        }

        public Squadron SpawnRestored(PlayerId owner, SquadronType squadronType, Vector3 position, Quaternion rotation,
            long entityId)
        {
            (PlayerId, SquadronType) key = (owner, squadronType);
            Squadron squadron;
            if (TryTakeWithId(key, entityId, out squadron)) squadron.Respawn(position, rotation);
            else squadron = _factory.Create(owner, squadronType, position, rotation, entityId);
            squadron.Released += () => HandleReleased(squadron, key);
            return squadron;
        }

        // Online client: the host reuses a pooled squadron under its id, so the local copy with that id comes back.
        // A copy still in its death presentation is despawned first; it leaves the locator before re-entering it.
        private bool TryTakeWithId((PlayerId, SquadronType) key, long entityId, out Squadron squadron)
        {
            for (int i = 0; i < _dying.Count; i++)
            {
                if (_dying[i].Squadron.EntityId != entityId) continue;
                squadron = _dying[i].Squadron;
                _dying.RemoveAt(i);
                squadron.Despawn();
                return true;
            }

            squadron = null;
            if (!_despawned.TryGetValue(key, out List<Squadron> squadrons)) return false;
            int index = squadrons.FindIndex(candidate => candidate.EntityId == entityId);
            if (index < 0) return false;
            squadron = squadrons[index];
            squadrons.RemoveAt(index);
            return true;
        }

        public void Tick()
        {
            for (int i = _dying.Count - 1; i >= 0; i--)
            {
                DyingSquadron dying = _dying[i];
                if (Time.time < dying.DespawnTime) continue;
                _dying.RemoveAt(i);
                dying.Squadron.Despawn();
                if (!_despawned.TryGetValue(dying.Key, out List<Squadron> squadrons))
                {
                    squadrons = new List<Squadron>();
                    _despawned.Add(dying.Key, squadrons);
                }

                squadrons.Add(dying.Squadron);
            }
        }

        // A squadron released without being destroyed is leaving with the scene and is not reused.
        private void HandleReleased(Squadron squadron, (PlayerId, SquadronType) key)
        {
            if (!squadron.IsDestroyed) return;
            _dying.Add(new DyingSquadron
            {
                Squadron = squadron,
                Key = key,
                DespawnTime = Time.time + DEATH_PRESENTATION_SECONDS
            });
        }

        // Per type: a few for production when buildable, plus the active limit of every hangar bay of the faction's
        // ships and space station that launches it.
        private Dictionary<SquadronType, int> CountPrewarm()
        {
            using (COUNT_PREWARM_MARKER.Auto())
            {
                FactionDefinition faction = _factions.Get(_owner.Faction);
                Dictionary<SquadronType, int> counts = new Dictionary<SquadronType, int>();
                foreach (SquadronType squadronType in faction.Squadrons.Keys) counts[squadronType] = BUILDABLE_PREWARM;
                foreach (var shipType in faction.Ships.Keys)
                {
                    ShipData ship = _assetService.Load<ShipData>(_units.GetShip(shipType).Data.AssetGUID);
                    foreach ((SquadronType type, int count) in HangarCapacity.LaunchedPerBay(ship)) AddCount(counts, type, count);
                }

                AddBay(counts, _assetService.Load<SpaceStationData>(nameof(SpaceStationData)).GetHangarBay(_owner.Faction));
                // Creating a hero registers it as owned. Create its first instance only on a real deployment.
                foreach (var entry in faction.Squadrons)
                    if (entry.Value.IsHero) counts.Remove(entry.Key);
                return counts;
            }
        }

        // What the player's station launches as the battle opens.
        private Dictionary<SquadronType, int> CountStation()
        {
            Dictionary<SquadronType, int> counts = new Dictionary<SquadronType, int>();
            AddBay(counts, _assetService.Load<SpaceStationData>(nameof(SpaceStationData)).GetHangarBay(_owner.Faction));
            return counts;
        }

        private static void AddBay(Dictionary<SquadronType, int> counts, HangarBay bay) =>
            AddCount(counts, bay.SquadronType, bay.MaxActive);

        private static void AddCount(Dictionary<SquadronType, int> counts, SquadronType type, int count)
        {
            counts.TryGetValue(type, out int current);
            counts[type] = current + count;
        }

        private bool TryTakeDespawned((PlayerId, SquadronType) key, out Squadron squadron)
        {
            squadron = null;
            if (!_despawned.TryGetValue(key, out List<Squadron> squadrons)) return false;
            for (int i = 0; i < squadrons.Count; i++)
            {
                if (!squadrons[i].CanRespawn) continue;
                squadron = squadrons[i];
                squadrons.RemoveAt(i);
                return true;
            }

            return false;
        }

        private struct DyingSquadron
        {
            public Squadron Squadron;
            public (PlayerId, SquadronType) Key;
            public float DespawnTime;
        }
    }
}
