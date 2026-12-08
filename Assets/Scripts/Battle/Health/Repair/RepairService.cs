using System.Collections.Generic;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Players;
using EmpireAtWar.Lifecycle;
using UnityEngine;

namespace EmpireAtWar.Battle.Health
{
    /// <summary>
    /// Host-only repair rules for every <see cref="IRepairSourceFacade"/>: each repairer ticks on its own interval,
    /// keeps its targets until they are full or leave its range, and fills free slots with the most damaged allied
    /// ships and structures that fewer than <see cref="RepairProfile.MaxHealersPerTarget"/> repairers already serve.
    /// A unit that lost hull or shields within <see cref="RepairProfile.PauseAfterHit"/> seconds is not repaired.
    /// </summary>
    public sealed class RepairService : ITickable, IInitializable, ILateDisposable
    {
        private const float STAGGER_STEP = 0.37f;

        private sealed class Repairer
        {
            public IEntity Entity;
            public IRepairSourceFacade Source;
            public float Timer;
            public readonly List<IEntity> Targets = new List<IEntity>();
        }

        // Any loss of hull or shields counts as a hit; repairs and shield regeneration only raise them.
        private sealed class HitWatch
        {
            private readonly RepairService _service;
            private readonly IHealthModelObserver _health;
            private float _lastHealth;

            public HitWatch(RepairService service, IHealthModelObserver health)
            {
                _service = service;
                _health = health;
                _lastHealth = health.Hull + health.Shields;
            }

            public IHealthModelObserver Health => _health;
            public float LastHitTime { get; private set; } = float.NegativeInfinity;

            public void HandleHealthChanged()
            {
                float health = _health.Hull + _health.Shields;
                if (health < _lastHealth) LastHitTime = _service._elapsed;
                _lastHealth = health;
            }
        }

        private readonly struct Candidate
        {
            public readonly IEntity Entity;
            public readonly float HullPercentage;

            public Candidate(IEntity entity, float hullPercentage)
            {
                Entity = entity;
                HullPercentage = hullPercentage;
            }
        }

        private sealed class MostDamagedFirst : IComparer<Candidate>
        {
            public int Compare(Candidate x, Candidate y) => x.HullPercentage.CompareTo(y.HullPercentage);
        }

        private static readonly MostDamagedFirst MOST_DAMAGED_FIRST = new MostDamagedFirst();

        private readonly IEntityLocator _entities;
        private readonly IPlayerRelations _relations;
        private readonly IMatchSession _session;
        private readonly List<Repairer> _repairers = new List<Repairer>();
        private readonly Dictionary<long, int> _claims = new Dictionary<long, int>();
        private readonly List<Candidate> _candidates = new List<Candidate>();
        private readonly Dictionary<IEntity, HitWatch> _hitWatches = new Dictionary<IEntity, HitWatch>();
        private int _addedRepairers;
        // Seconds advanced by this service; the pause after a hit is measured on it.
        private float _elapsed;

        public RepairService(IEntityLocator entities, IPlayerRelations relations, IMatchSession session)
        {
            _entities = entities;
            _relations = relations;
            _session = session;
        }

        public void Initialize()
        {
            _entities.EntityAdded += HandleEntityAdded;
            _entities.EntityRemoved += HandleEntityRemoved;
            foreach (IEntity entity in _entities.Entities) HandleEntityAdded(entity);
        }

        public void LateDispose()
        {
            _entities.EntityAdded -= HandleEntityAdded;
            _entities.EntityRemoved -= HandleEntityRemoved;
            Clear();
        }

        /// <summary>Number of repairers currently working on the entity.</summary>
        public int GetHealerCount(long entityId) => _claims.TryGetValue(entityId, out int count) ? count : 0;

        public void Tick() => Advance(Time.deltaTime);

        public void Advance(float deltaTime)
        {
            if (!_session.IsAuthority) return;
            _elapsed += deltaTime;
            for (int i = 0; i < _repairers.Count; i++)
            {
                Repairer repairer = _repairers[i];
                repairer.Timer -= deltaTime;
                if (repairer.Timer > 0f) continue;
                float interval = repairer.Source.Profile.Interval;
                // A long frame runs one tick, not a burst of catch-up repairs.
                repairer.Timer = Mathf.Max(repairer.Timer + interval, 0f);
                RunTick(repairer);
            }
        }

        public void Clear()
        {
            foreach (Repairer repairer in _repairers)
            {
                if (repairer.Targets.Count == 0) continue;
                repairer.Targets.Clear();
                repairer.Source.SetTargets(repairer.Targets);
            }
            _repairers.Clear();
            _claims.Clear();
            _candidates.Clear();
            foreach (HitWatch watch in _hitWatches.Values) watch.Health.OnValueChanged -= watch.HandleHealthChanged;
            _hitWatches.Clear();
            _addedRepairers = 0;
        }

        private void RunTick(Repairer repairer)
        {
            IRepairSourceFacade source = repairer.Source;
            if (!source.CanRepair)
            {
                ReleaseAll(repairer);
                return;
            }

            RepairProfile profile = source.Profile;
            Vector3 origin = source.Position;
            float radiusSquared = profile.Radius * profile.Radius;
            bool changed = false;
            List<IEntity> targets = repairer.Targets;
            for (int i = targets.Count - 1; i >= 0; i--)
            {
                if (IsValidTarget(repairer, targets[i], origin, radiusSquared, out _)) continue;
                Release(targets[i].Id);
                targets.RemoveAt(i);
                changed = true;
            }

            if (targets.Count < profile.MaxTargets)
            {
                _candidates.Clear();
                foreach (IEntity entity in _entities.Entities)
                {
                    if (targets.Contains(entity) || GetHealerCount(entity.Id) >= profile.MaxHealersPerTarget ||
                        !IsValidTarget(repairer, entity, origin, radiusSquared, out IRepairableFacade repairable))
                        continue;
                    _candidates.Add(new Candidate(entity, repairable.HullPercentage));
                }
                _candidates.Sort(MOST_DAMAGED_FIRST);
                for (int i = 0; i < _candidates.Count && targets.Count < profile.MaxTargets; i++)
                {
                    IEntity entity = _candidates[i].Entity;
                    targets.Add(entity);
                    _claims[entity.Id] = GetHealerCount(entity.Id) + 1;
                    changed = true;
                }
                _candidates.Clear();
            }

            for (int i = 0; i < targets.Count; i++)
            {
                IRepairableFacade target = targets[i].GetFacade<IRepairableFacade>();
                target.Repair(profile.GetFractionPerTick(target.MaxHull));
            }
            if (changed) source.SetTargets(targets);
        }

        private bool IsValidTarget(Repairer repairer, IEntity entity, Vector3 origin, float radiusSquared,
            out IRepairableFacade repairable)
        {
            repairable = null;
            return entity != repairer.Entity && !entity.Status.IsDestroyed &&
                   _relations.IsAllied(repairer.Entity.Owner, entity.Owner) &&
                   entity.TryGetFacade(out repairable) && repairable.NeedsRepair &&
                   !IsPausedAfterHit(entity, repairer.Source.Profile) &&
                   entity.TryGetFacade(out IEntityTransformFacade transform) &&
                   PlanarDistanceSquared(transform.Transform.position, origin) <= radiusSquared;
        }

        // A unit that lost hull or shields within the profile's pause takes no repair from this repairer.
        private bool IsPausedAfterHit(IEntity entity, RepairProfile profile) =>
            _hitWatches.TryGetValue(entity, out HitWatch watch) && _elapsed - watch.LastHitTime < profile.PauseAfterHit;

        // The range ring is flat: ships fly at height tiers far above or below a repairer, so height is ignored.
        private static float PlanarDistanceSquared(Vector3 a, Vector3 b)
        {
            float x = a.x - b.x;
            float z = a.z - b.z;
            return x * x + z * z;
        }

        private void HandleEntityAdded(IEntity entity)
        {
            if (entity.TryGetFacade(out IRepairableFacade _) && !_hitWatches.ContainsKey(entity))
            {
                var watch = new HitWatch(this, entity.Health());
                watch.Health.OnValueChanged += watch.HandleHealthChanged;
                _hitWatches.Add(entity, watch);
            }
            if (!entity.TryGetFacade(out IRepairSourceFacade source)) return;
            // Staggered first ticks keep many repairers built together from all working on the same frame.
            float stagger = _addedRepairers++ * STAGGER_STEP % 1f;
            _repairers.Add(new Repairer { Entity = entity, Source = source, Timer = source.Profile.Interval * stagger });
        }

        private void HandleEntityRemoved(IEntity entity)
        {
            if (_hitWatches.Remove(entity, out HitWatch watch)) watch.Health.OnValueChanged -= watch.HandleHealthChanged;
            for (int i = _repairers.Count - 1; i >= 0; i--)
            {
                Repairer repairer = _repairers[i];
                if (repairer.Entity == entity)
                {
                    ReleaseAll(repairer);
                    _repairers.RemoveAt(i);
                    continue;
                }
                if (!repairer.Targets.Remove(entity)) continue;
                Release(entity.Id);
                repairer.Source.SetTargets(repairer.Targets);
            }
            _claims.Remove(entity.Id);
        }

        private void ReleaseAll(Repairer repairer)
        {
            if (repairer.Targets.Count == 0) return;
            foreach (IEntity target in repairer.Targets) Release(target.Id);
            repairer.Targets.Clear();
            repairer.Source.SetTargets(repairer.Targets);
        }

        private void Release(long entityId)
        {
            int count = GetHealerCount(entityId) - 1;
            if (count > 0) _claims[entityId] = count;
            else _claims.Remove(entityId);
        }
    }
}
