using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using EmpireAtWar.Battle.Abilities;
using EmpireAtWar.Battle.Economy;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.DefendPlatforms;
using EmpireAtWar.Battle.Entities.Structures;
using EmpireAtWar.Battle.Players;
using EmpireAtWar.Services.Cheats;
using EmpireAtWar.Views.Cheats;
using EmpireAtWar.Lifecycle;

namespace EmpireAtWar.Presenters.Cheats
{
    public sealed class CheatPresenter : IInitializable, ILateDisposable
    {
        private const bool SUPER_WEAPON_COOLDOWN_DISABLED_BY_DEFAULT = true;

        private readonly ICheatView _view;
        private readonly ICheatService _cheatService;
        private readonly CheatWorldService _worldCheats;
        private readonly IProductionService _factionService;
        private readonly DefendPlatformCatalog _platformCatalog;
        private readonly IPlayerRoster _players;
        private readonly IPlayerRelations _relations;
        private readonly SuperWeaponCatalog _superWeapons;
        private readonly PlayerSlot _owner;
        private readonly List<PlayerSlot> _enemies = new();

        private readonly FactionCatalog _factionCatalog;
        private FactionType _selectedFaction;

        public CheatPresenter(
            ICheatView view,
            ICheatService cheatService,
            FactionCatalog factionCatalog,
            CheatWorldService worldCheats,
            IProductionService factionService,
            DefendPlatformCatalog platformCatalog,
            SuperWeaponCatalog superWeapons,
            IPlayerRoster players,
            IPlayerRelations relations,
            PlayerSlot owner)
        {
            _view = view;
            _factionCatalog = factionCatalog;
            _cheatService = cheatService;
            _worldCheats = worldCheats;
            _factionService = factionService;
            _platformCatalog = platformCatalog;
            _superWeapons = superWeapons;
            _players = players;
            _relations = relations;
            _owner = owner;
        }

        public void Initialize()
        {
            _enemies.Clear();
            foreach (PlayerSlot player in _players.Players)
            {
                if (_relations.IsHostile(_owner.Id, player.Id)) _enemies.Add(player);
            }
            _view.SetEnemies(_enemies);
            List<DefendPlatformType> platforms = new List<DefendPlatformType>(_platformCatalog.Entries.Keys);
            platforms.Sort((left, right) => ((int)left).CompareTo((int)right));
            _view.SetPlatforms(platforms);
            _view.SetSuperWeapons(_superWeapons.Types.ToArray());

            List<FactionType> factions = BuildShipCatalog();
            _view.SetFactions(factions);
            if (factions.Count > 0)
            {
                SelectFaction(factions[0]);
            }
            else
            {
                _view.SetShips(Array.Empty<ShipType>());
            }

            _cheatService.SetSuperWeaponCooldownDisabled(SUPER_WEAPON_COOLDOWN_DISABLED_BY_DEFAULT);
            _view.SetSuperWeaponCooldownDisabled(SUPER_WEAPON_COOLDOWN_DISABLED_BY_DEFAULT);

            _view.FactionSelected += SelectFaction;
            _view.AddMoneyRequested += AddMoney;
            _view.AddReinforcementRequested += AddReinforcement;
            _view.SpawnForceRequested += SpawnForce;
            _view.GrantSuperWeaponRequested += GrantSuperWeapon;
            _view.GrantAllSuperWeaponsRequested += GrantAllSuperWeapons;
            _view.SuperWeaponCooldownToggled += SetSuperWeaponCooldownDisabled;
            _view.RangeDebugToggled += SetRangeDebug;
            _view.ShipAvoidanceToggled += SetShipAvoidance;
            _view.ShipHeightSeparationToggled += SetShipHeightSeparation;
            _view.AvoidanceDebugToggled += SetAvoidanceDebug;
            _view.DestroyOwnShipsRequested += DestroyOwnShips;
            _view.DestroyOwnSquadronsRequested += DestroyOwnSquadrons;
            _view.DamageSelectedRequested += DamageSelected;
            _view.LevelUpStationRequested += LevelUpStation;
            _view.SpawnAllShipsRequested += SpawnAllShips;
            _view.AddPlatformReinforcementRequested += AddPlatformReinforcement;
            _view.SpawnPlatformRequested += SpawnPlatform;
            _view.AddEnemyMoneyRequested += AddEnemyMoney;
            _view.AddAllEnemiesMoneyRequested += AddAllEnemiesMoney;
            _view.LevelUpEnemyStationRequested += LevelUpEnemyStation;
            _view.LevelUpAllEnemyStationsRequested += LevelUpAllEnemyStations;
        }

        public void LateDispose()
        {
            _view.FactionSelected -= SelectFaction;
            _view.AddMoneyRequested -= AddMoney;
            _view.AddReinforcementRequested -= AddReinforcement;
            _view.SpawnForceRequested -= SpawnForce;
            _view.GrantSuperWeaponRequested -= GrantSuperWeapon;
            _view.GrantAllSuperWeaponsRequested -= GrantAllSuperWeapons;
            _view.SuperWeaponCooldownToggled -= SetSuperWeaponCooldownDisabled;
            _view.RangeDebugToggled -= SetRangeDebug;
            _view.ShipAvoidanceToggled -= SetShipAvoidance;
            _view.ShipHeightSeparationToggled -= SetShipHeightSeparation;
            _view.AvoidanceDebugToggled -= SetAvoidanceDebug;
            _view.DestroyOwnShipsRequested -= DestroyOwnShips;
            _view.DestroyOwnSquadronsRequested -= DestroyOwnSquadrons;
            _view.DamageSelectedRequested -= DamageSelected;
            _view.LevelUpStationRequested -= LevelUpStation;
            _view.SpawnAllShipsRequested -= SpawnAllShips;
            _view.AddPlatformReinforcementRequested -= AddPlatformReinforcement;
            _view.SpawnPlatformRequested -= SpawnPlatform;
            _view.AddEnemyMoneyRequested -= AddEnemyMoney;
            _view.AddAllEnemiesMoneyRequested -= AddAllEnemiesMoney;
            _view.LevelUpEnemyStationRequested -= LevelUpEnemyStation;
            _view.LevelUpAllEnemyStationsRequested -= LevelUpAllEnemyStations;
        }

        private List<FactionType> BuildShipCatalog()
        {
            List<FactionType> factions = new List<FactionType>();
            foreach (FactionDefinition faction in _factionCatalog.Factions)
            {
                factions.Add(faction.FactionType);
            }

            return factions;
        }

        private void SelectFaction(FactionType factionType)
        {
            _selectedFaction = factionType;
            List<ShipType> ships = new List<ShipType>(_factionCatalog.Get(factionType).Ships.Keys);
            ships.Sort((left, right) => ((int)left).CompareTo((int)right));
            _view.SetShips(ships);
        }

        private void AddMoney(string value)
        {
            if (!TryParseMoney(value, out float amount)) return;
            _cheatService.AddMoney(amount);
            _view.SetStatus($"Added {amount:0.##} money.");
        }

        private void AddReinforcement(ShipType shipType)
        {
            _cheatService.AddShipReinforcement(CreateRequest(_selectedFaction, shipType));
            _view.SetStatus($"Added {UnitKeys.Get(shipType)} to reinforcement.");
        }

        private void SpawnForce(ShipType shipType)
        {
            bool spawned = _cheatService.ForceSpawnShipAtDefaultZone(CreateRequest(_selectedFaction, shipType));
            _view.SetStatus(spawned
                ? $"Spawned {UnitKeys.Get(shipType)} at the default zone."
                : "No player-owned reinforcement zone is available.");
        }

        private void GrantSuperWeapon(SuperWeaponType type)
        {
            _view.SetStatus(_cheatService.GrantSuperWeapon(type)
                ? $"{SuperWeaponKeys.Get(type)} is ready to fire."
                : $"{SuperWeaponKeys.Get(type)} is already charging or ready.");
        }

        private void GrantAllSuperWeapons()
        {
            int count = _superWeapons.SuperWeapons.Count;
            int granted = 0;
            foreach (SuperWeaponType type in _superWeapons.Types)
            {
                if (_cheatService.GrantSuperWeapon(type)) granted++;
            }

            _view.SetStatus(granted == count
                ? "All superweapons are ready to fire."
                : $"Granted {granted} of {count}; the rest were already charging or ready.");
        }

        private void SetSuperWeaponCooldownDisabled(bool isDisabled)
        {
            _cheatService.SetSuperWeaponCooldownDisabled(isDisabled);
            _view.SetStatus(isDisabled
                ? "Orbital cooldown off: a ready strike can fire at once."
                : "Orbital cooldown on.");
        }

        private void SetRangeDebug(bool isEnabled)
        {
            _cheatService.SetRangeDebug(isEnabled);
            _view.SetStatus(isEnabled
                ? "Range debug on: select units to see attack (red) and radar (blue) range."
                : "Range debug off.");
        }

        private void SetShipAvoidance(bool isEnabled)
        {
            _cheatService.SetShipAvoidance(isEnabled);
            _view.SetStatus(isEnabled
                ? "Speed planning on: ships keep their routes and time their speed around other ships."
                : "Speed planning off: ships fly their routes at route speed.");
        }

        private void SetShipHeightSeparation(bool isEnabled)
        {
            _cheatService.SetShipHeightSeparation(isEnabled);
            _view.SetStatus(isEnabled
                ? "Height separation on: the smaller of two meeting ships passes over or under the other."
                : "Height separation off: shifted ships return to their base height.");
        }

        private void SetAvoidanceDebug(bool isEnabled)
        {
            _cheatService.SetAvoidanceDebug(isEnabled);
            _view.SetStatus(isEnabled ? "Speed-planning hulls shown (host only)." : "Speed-planning hulls hidden.");
        }

        private void DestroyOwnShips()
        {
            int destroyed = _cheatService.DestroyOwnShips();
            _view.SetStatus(destroyed > 0
                ? $"Destroyed {destroyed} of your ships."
                : "You have no ships to destroy.");
        }

        private void DestroyOwnSquadrons()
        {
            int destroyed = _cheatService.DestroyOwnSquadrons();
            _view.SetStatus(destroyed > 0
                ? $"Destroyed {destroyed} of your squadrons."
                : "You have no squadrons to destroy.");
        }

        private void DamageSelected(float hullFraction)
        {
            int damaged = _cheatService.DamageSelectedUnits(hullFraction);
            _view.SetStatus(damaged > 0
                ? $"Took {hullFraction * 100f:0}% hull from {damaged} selected units."
                : "Select units to damage.");
        }

        private void LevelUpStation()
        {
            _view.SetStatus(_factionService.ForceUpgradeStation()
                ? "Station upgraded by one level. Queued upgrades were refunded."
                : "Station is at maximum level or no production base is available.");
        }

        private void SpawnAllShips(FactionType faction)
        {
            int spawned = 0;
            FactionDefinition definition = _factionCatalog.Get(faction);
            Dictionary<ShipType, FactionData> ships = definition.Ships;
            foreach (ShipType type in ships.Keys)
            {
                if (_cheatService.ForceSpawnShipAtDefaultZone(CreateRequest(faction, type))) spawned++;
            }
            _view.SetStatus($"Spawned {spawned} of {ships.Count} {definition.DisplayName} ships; others had no valid spawn position.");
        }

        private void AddPlatformReinforcement(DefendPlatformType type)
        {
            _worldCheats.AddPlatformReinforcement(new DefendPlatformUnitRequest(_platformCatalog.Get(type), type));
            _view.SetStatus($"Added {StructureKeys.Get(type)} to reinforcement.");
        }

        private void SpawnPlatform(DefendPlatformType type)
        {
            bool spawned = _worldCheats.ForceSpawnPlatform(
                new DefendPlatformUnitRequest(_platformCatalog.Get(type), type));
            _view.SetStatus(spawned ? $"Spawned {StructureKeys.Get(type)} in the home area."
                : "No valid defense platform position is available in the home area.");
        }

        private bool TryParseMoney(string value, out float amount)
        {
            if (float.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out amount)
                && amount > 0f && !float.IsNaN(amount) && !float.IsInfinity(amount)) return true;

            _view.SetStatus("Enter a positive, finite money amount.");
            return false;
        }

        private void AddEnemyMoney(PlayerId enemy, string value)
        {
            if (!TryParseMoney(value, out float amount)) return;
            _worldCheats.AddEnemyMoney(enemy, amount);
            _view.SetStatus($"Added {amount:0.##} money to {enemy}.");
        }

        private void AddAllEnemiesMoney(string value)
        {
            if (!TryParseMoney(value, out float amount)) return;
            foreach (PlayerSlot enemy in _enemies) _worldCheats.AddEnemyMoney(enemy.Id, amount);
            _view.SetStatus($"Added {amount:0.##} money to each of {_enemies.Count} enemies.");
        }

        private void LevelUpEnemyStation(PlayerId enemy)
        {
            _view.SetStatus(_worldCheats.ForceUpgradeEnemyStation(enemy)
                ? $"{enemy} station upgraded by one level."
                : $"{enemy} station is at maximum level or has no production base.");
        }

        private void LevelUpAllEnemyStations()
        {
            int upgraded = 0;
            foreach (PlayerSlot enemy in _enemies)
            {
                if (_worldCheats.ForceUpgradeEnemyStation(enemy.Id)) upgraded++;
            }

            _view.SetStatus($"Upgraded {upgraded} of {_enemies.Count} enemy stations by one level.");
        }

        private ShipUnitRequest CreateRequest(FactionType faction, ShipType shipType)
        {
            return new ShipUnitRequest(_factionCatalog.Get(faction).Ships[shipType], shipType);
        }
    }
}
