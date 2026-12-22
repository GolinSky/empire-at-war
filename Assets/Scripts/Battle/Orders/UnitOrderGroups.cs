using System;
using EmpireAtWar.Battle.Navigation;

namespace EmpireAtWar.Battle.Orders
{
    /// <summary>
    /// Ids of order groups (plan Ship_Speed_Planning_SIPP, T0): every unit that gets one order from
    /// <see cref="UnitOrderService"/> shares its id, and keeps it through its own re-plans until its next order. A unit
    /// given an order outside the service gets an id of its own. Ships of one group route around each other
    /// unless both fly lanes of one group path (T7).
    /// T7: an order with a formation point also records where it sent the group (<see cref="Formation"/>).
    /// </summary>
    public sealed class UnitOrderGroups
    {
        private int _last;
        private int _open;
        private int _depth;
        private ShipGroupFormation _formation;

        /// <summary>The open order's formation; unset outside an order or for an order without one.</summary>
        public ShipGroupFormation Formation => _open != 0 ? _formation : default;

        /// <summary>Opens the group of one order; nested opens (an order that issues another) share it.</summary>
        public Scope Open()
        {
            if (_depth++ == 0)
            {
                _open = ++_last;
                _formation = default;
            }
            return new Scope(this);
        }

        /// <summary>The open order's id, or a new id of its own outside any order.</summary>
        public int Take() => _open != 0 ? _open : ++_last;

        /// <summary>Records where the open order sends its ships; set before the ships take the order.</summary>
        public void SetFormation(ShipGroupFormation formation)
        {
            if (_open == 0)
            {
                throw new InvalidOperationException("A formation belongs to an open order group.");
            }
            _formation = formation;
        }

        private void Close()
        {
            if (--_depth == 0)
            {
                _open = 0;
                _formation = default;
            }
        }

        public readonly struct Scope : IDisposable
        {
            private readonly UnitOrderGroups _groups;

            public Scope(UnitOrderGroups groups) => _groups = groups;

            public void Dispose() => _groups.Close();
        }
    }
}
