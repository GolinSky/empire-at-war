using EmpireAtWar.Battle.Economy;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Players;

namespace EmpireAtWar.Battle.EnemyAi
{
    /// <summary>
    /// The one answer to which units an AI player may order: its station level reached the unit's, and a ship sold only
    /// at the Merchant Space Dock counts as locked while the AI does not own the dock (user 2026-12-22).
    /// </summary>
    public sealed class EnemyUnitUnlocks
    {
        private readonly EnemyFactionModel _factionModel;
        private readonly IDockAccess _docks;
        private readonly PlayerSlot _owner;

        public EnemyUnitUnlocks(EnemyFactionModel factionModel, IDockAccess docks, PlayerSlot owner)
        {
            _factionModel = factionModel;
            _docks = docks;
            _owner = owner;
        }

        public bool IsUnlocked(UnitTypeId unit, FactionData data) => IsLevelReached(data) && !NeedsDock(unit);

        /// <summary>The level is reached; only the missing dock keeps the AI from ordering the ship.</summary>
        public bool IsLockedByDock(UnitTypeId unit, FactionData data) => IsLevelReached(data) && NeedsDock(unit);

        /// <summary>A dock ship while this AI owns the dock, whatever its level.</summary>
        public bool IsSoldAtOwnDock(UnitTypeId unit) => IsDockShip(unit) && OwnsDock;

        public bool OwnsDock => _docks.OwnsDock(_owner.Id);

        private bool NeedsDock(UnitTypeId unit) => IsDockShip(unit) && !OwnsDock;

        private bool IsDockShip(UnitTypeId unit) => unit.IsShip && _factionModel.IsDockShip(unit.ShipType);

        /// <summary>The level part alone, for purchases the dock never sells (structures, research).</summary>
        public bool IsLevelReached(FactionData data) => data.AvailableLevel <= _factionModel.CurrentLevel;
    }
}
