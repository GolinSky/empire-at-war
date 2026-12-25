#if DEVELOPMENT_BUILD || UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Battle.Economy;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.Ships;
using EmpireAtWar.Battle.Entities.SpaceStations;
using EmpireAtWar.Battle.Players;
using EmpireAtWar.Composition;
using EmpireAtWar.Services.Cheats;
using UnityEngine;
using global::VContainer;

namespace EmpireAtWar.Game.DevBattles
{
    /// <summary>
    /// Brings the groups of a scripted battle into the map, each for its own player, and keeps the stations alive: a
    /// lost station can end the battle in the middle of a step.
    /// </summary>
    public sealed class ScenarioSpawner
    {
        // Everything unchanged except the damage taken: none.
        private static readonly CombatStatModifier _invulnerable = new CombatStatModifier(1f, 1f, 1f, 1f, 0f);

        private readonly IEntityLocator _locator;
        private readonly FactionCatalog _factions;
        private readonly UnitCatalog _units;
        private readonly ILocalPlayer _localPlayer;
        private readonly IPlayerRoster _players;
        private readonly PlayerScopeBootstrap _playerScopes;
        private readonly PlayerFactoryLookup _factories;
        private readonly IShipSpawnPoints _spawnPoints;

        public ScenarioSpawner(IEntityLocator locator, FactionCatalog factions, UnitCatalog units,
            ILocalPlayer localPlayer, IPlayerRoster players, PlayerScopeBootstrap playerScopes,
            PlayerFactoryLookup factories, IShipSpawnPoints spawnPoints)
        {
            _locator = locator;
            _factions = factions;
            _units = units;
            _localPlayer = localPlayer;
            _players = players;
            _playerScopes = playerScopes;
            _factories = factories;
            _spawnPoints = spawnPoints;
        }

        /// <summary>Spawns every group member at its owner's home zone; returns how many.</summary>
        public int SpawnGroups(ScenarioFile file, ScenarioManifest manifest)
        {
            // Ids are sequential: ships the AI bought before it was frozen have lower ones and join no group.
            manifest.firstSpawnId = _locator.Entities.Select(entity => entity.Id).DefaultIfEmpty().Max() + 1L;
            int spawned = 0;
            foreach (ScenarioFile.GroupSetup group in file.groups)
            {
                PlayerSlot owner = _players.Get(new PlayerId(group.owner));
                FactionDefinition faction = _factions.Get(owner.Faction);
                foreach (string typeName in group.types)
                {
                    ShipType type = ShipOf(typeName).ShipType;
                    FactionData data = faction.Ships[type];
                    if (!TrySpawn(owner.Id, type, data))
                    {
                        throw new InvalidOperationException($"Spawn refused: {typeName} of {group.name}");
                    }

                    spawned++;
                }
            }

            return spawned;
        }

        /// <summary>
        /// Gives each group member its entity id: the lowest unused scenario ship id of its owner and type, in group
        /// order.
        /// </summary>
        public void AssignGroups(ScenarioFile file, ScenarioManifest manifest)
        {
            manifest.groups.Clear();
            List<IEntity> ships = _locator.Entities
                .Where(entity => entity.Id >= manifest.firstSpawnId && entity.IsShip())
                .OrderBy(entity => entity.Id).ToList();
            foreach (ScenarioFile.GroupSetup group in file.groups)
            {
                var owner = new PlayerId(group.owner);
                var ids = new List<long>();
                foreach (string typeName in group.types)
                {
                    UnitTypeId type = ShipOf(typeName);
                    IEntity ship = ships.First(entity => entity.Owner == owner && entity.IsUnitType(type));
                    ships.Remove(ship);
                    ids.Add(ship.Id);
                    // Scenario ships take no damage: a target or an attacker that dies changes every later step.
                    ship.GetFacade<ICombatModifiersFacade>().Modifiers.Add(_invulnerable);
                }

                manifest.groups.Add(new ScenarioManifest.GroupIds
                {
                    name = group.name, owner = group.owner, types = group.types, entityIds = ids.ToArray()
                });
            }
        }

        /// <summary>Every player's station takes no damage from now on; it still fires.</summary>
        public void ProtectStations(ScenarioManifest manifest)
        {
            var protectedIds = new List<long>();
            foreach (IEntity entity in _locator.Entities)
            {
                if (!entity.IsPlayerBase())
                {
                    continue;
                }

                entity.GetFacade<ICombatModifiersFacade>().Modifiers.Add(_invulnerable);
                protectedIds.Add(entity.Id);
            }

            manifest.invulnerableStations = protectedIds.ToArray();
        }

        private UnitTypeId ShipOf(string key) =>
            _units.TryGetByKey(key, out UnitDefinition unit) && unit.TypeId.IsShip
                ? unit.TypeId
                : throw new KeyNotFoundException($"No ship has the key '{key}'.");

        // The human's ships take the cheat panel's path, which also counts their unit capacity; an AI has no cheats.
        private bool TrySpawn(PlayerId owner, ShipType type, FactionData data)
        {
            if (_localPlayer.IsLocal(owner))
            {
                return _playerScopes.ContainerOf(owner).Resolve<ICheatService>()
                    .ForceSpawnShipAtDefaultZone(new ShipUnitRequest(data, type));
            }

            if (!_spawnPoints.TryGetDefaultZoneSpawnPosition(owner, type, ShipLandingFacing.Station,
                    out Vector3 position))
            {
                return false;
            }

            _factories.Spawn(owner, UnitTypeId.Ship(type), position);
            return true;
        }
    }
}
#endif
