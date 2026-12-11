using System;

namespace EmpireAtWar.Battle.Orders
{
    /// <summary>
    /// Ids of order groups (plan Ship_Speed_Planning_SIPP, T0): every unit that gets one order from
    /// <see cref="UnitOrderService"/> shares its id, and keeps it through its own re-plans until its next order. A unit
    /// given an order outside the service gets an id of its own. Ships of one group do not route around each other.
    /// </summary>
    public sealed class UnitOrderGroups
    {
        private int _last;
        private int _open;
        private int _depth;

        /// <summary>Opens the group of one order; nested opens (an order that issues another) share it.</summary>
        public Scope Open()
        {
            if (_depth++ == 0) _open = ++_last;
            return new Scope(this);
        }

        /// <summary>The open order's id, or a new id of its own outside any order.</summary>
        public int Take() => _open != 0 ? _open : ++_last;

        private void Close()
        {
            if (--_depth == 0) _open = 0;
        }

        public readonly struct Scope : IDisposable
        {
            private readonly UnitOrderGroups _groups;

            public Scope(UnitOrderGroups groups) => _groups = groups;

            public void Dispose() => _groups.Close();
        }
    }
}
