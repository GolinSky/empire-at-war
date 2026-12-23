using System.Collections.Generic;
using EmpireAtWar.Battle.EnemyAi;
using EmpireAtWar.Battle.Entities;

namespace EmpireAtWar.Tests.Editor
{
    /// <summary>Unit prices, levels and owned counts a fleet plan test sets by hand.</summary>
    internal sealed class TestFleetUnits : IFleetUnitStatus
    {
        private readonly Dictionary<UnitTypeId, (float Price, int Capacity, int Level)> _units =
            new Dictionary<UnitTypeId, (float, int, int)>();
        private readonly Dictionary<UnitTypeId, int> _owned = new Dictionary<UnitTypeId, int>();
        private readonly Dictionary<FleetJob, int> _hangarWings = new Dictionary<FleetJob, int>();
        private readonly HashSet<UnitTypeId> _blocked = new HashSet<UnitTypeId>();
        private readonly HashSet<UnitTypeId> _busy = new HashSet<UnitTypeId>();
        private readonly HashSet<UnitTypeId> _heroes = new HashSet<UnitTypeId>();
        private readonly HashSet<UnitTypeId> _dockOnly = new HashSet<UnitTypeId>();

        public int Level { get; set; } = 5;

        public TestFleetUnits Unit(UnitTypeId unit, float price, int capacity = 1, int level = 1)
        {
            _units[unit] = (price, capacity, level);
            return this;
        }

        public TestFleetUnits Own(UnitTypeId unit, int count)
        {
            _owned[unit] = count;
            return this;
        }

        /// <summary>The type is unlocked but its limit is reached.</summary>
        public TestFleetUnits Block(UnitTypeId unit)
        {
            _blocked.Add(unit);
            return this;
        }

        /// <summary>The type is offered but cannot be queued right now (full queue, a build waits to deploy).</summary>
        public TestFleetUnits Busy(UnitTypeId unit)
        {
            _busy.Add(unit);
            return this;
        }

        /// <summary>The type is a hero in its faction data.</summary>
        public TestFleetUnits Hero(UnitTypeId unit)
        {
            _heroes.Add(unit);
            return this;
        }

        public TestFleetUnits HangarWings(FleetJob job, int count)
        {
            _hangarWings[job] = count;
            return this;
        }

        /// <summary>The type is sold only at a dock the AI does not own.</summary>
        public TestFleetUnits DockOnly(UnitTypeId unit)
        {
            _dockOnly.Add(unit);
            return this;
        }

        public bool IsUnlocked(UnitTypeId unit) => IsLevelReached(unit) && !_dockOnly.Contains(unit);
        public bool IsLockedByDock(UnitTypeId unit) => IsLevelReached(unit) && _dockOnly.Contains(unit);
        private bool IsLevelReached(UnitTypeId unit) => _units.TryGetValue(unit, out var data) && data.Level <= Level;
        public bool IsOffered(UnitTypeId unit) => IsUnlocked(unit) && !_blocked.Contains(unit);
        public bool CanOrder(UnitTypeId unit) => IsOffered(unit) && !_busy.Contains(unit);
        public float GetPrice(UnitTypeId unit) => _units[unit].Price;
        // Value equal to price: every unit rates the same per credit, so the fewest-owned rule decides as before.
        public float GetCombatValue(UnitTypeId unit) => _units[unit].Price;
        public int GetCapacity(UnitTypeId unit) => _units[unit].Capacity;
        public int GetOwned(UnitTypeId unit) => _owned.TryGetValue(unit, out int count) ? count : 0;
        public int GetHangarWings(FleetJob job) => _hangarWings.TryGetValue(job, out int count) ? count : 0;
        public bool IsHero(UnitTypeId unit) => _heroes.Contains(unit);
    }
}
