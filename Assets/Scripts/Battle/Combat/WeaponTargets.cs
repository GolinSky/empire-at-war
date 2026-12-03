using System;
using System.Collections.Generic;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Health;

namespace EmpireAtWar.Battle.Combat
{
    /// <summary>
    /// What one <see cref="WeaponComponent"/> is told to fight: the main target, the listed groups and their
    /// destroyed subscriptions, plus the rules that keep heavy guns off strikecraft.
    /// </summary>
    internal sealed class WeaponTargets
    {
        private readonly List<TargetGroup> _attackDataList = new List<TargetGroup>();
        private readonly HashSet<TargetGroup> _subscribedGroups = new HashSet<TargetGroup>();
        private TargetGroup _mainAttackData = null;
        // The main target came from a direct attack order (AttackType.OrderedTarget). Written only by SetMainTarget
        // together with _mainAttackData: a flag left set after its target cleared froze all target selection (2026-11-27).
        private bool _mainIsOrdered;

        internal TargetGroup Main => _mainAttackData;

        internal bool IsMainOrdered => _mainIsOrdered;

        internal List<TargetGroup> Listed => _attackDataList;

        // A visible hostile ship is near, refreshed with the group sort (see IgnoresStrikecraft).
        internal bool ShipsNear { get; set; }

        // Attack-move: guns share out over the enemies they reach instead of all firing at one (see IsCrowded).
        internal bool SpreadsFire { get; set; }

        private bool IsStrikecraftOrdered => _mainIsOrdered && _mainAttackData.TargetClass.IsStrikecraft();

        // The main target is a ship, or a visible hostile ship is near.
        private bool IsEngagedWithShips =>
            ShipsNear || _mainAttackData != null && !_mainAttackData.TargetClass.IsStrikecraft();

        internal void SetMainTarget(TargetGroup attackData, bool isOrdered)
        {
            _mainAttackData = attackData;
            _mainIsOrdered = isOrdered;
        }

        /// <summary>
        /// Heavy guns (weapons built for ships) leave strikecraft to lasers and point defense while the ship fights a
        /// ship or one is near. A direct attack order on strikecraft opens them to every gun.
        /// </summary>
        internal bool IgnoresStrikecraft(WeaponHardPoint weapon) =>
            weapon.ShipsOnly ||
            weapon.PreferredTarget == TargetPreference.Ships && IsEngagedWithShips && !IsStrikecraftOrdered;

        /// <summary>An ordered strikecraft target comes first for heavy guns too; the main block leads the candidates.</summary>
        internal TargetPreference GetSelectionPreference(WeaponHardPoint weapon) =>
            IsStrikecraftOrdered && weapon.PreferredTarget == TargetPreference.Ships
                ? TargetPreference.Any
                : weapon.PreferredTarget;

        internal bool CanEngage(WeaponHardPoint weapon, ShipClass targetClass) =>
            weapon.CanEngage(targetClass) && (!targetClass.IsStrikecraft() || !IgnoresStrikecraft(weapon));

        // Destroyed groups stay listed until the next rebuild; they no longer count as targets.
        internal bool HasTarget(IDamageableFacade healthFacade)
        {
            for (int i = 0; i < _attackDataList.Count; i++)
                if (!_attackDataList[i].IsDestroyed && _attackDataList[i].IsFrom(healthFacade)) return true;
            return false;
        }

        internal bool HasSameSource(TargetGroup attackData)
        {
            for (int i = 0; i < _attackDataList.Count; i++)
                if (!_attackDataList[i].IsDestroyed && attackData.SameSource(_attackDataList[i])) return true;
            return false;
        }

        internal void Subscribe(TargetGroup group, Action onDestroyed)
        {
            if (!_subscribedGroups.Add(group)) return;
            group.Destroyed += onDestroyed;
        }

        internal void UnsubscribeIfUnused(TargetGroup group, Action onDestroyed)
        {
            if (group == null || ReferenceEquals(group, _mainAttackData) || _attackDataList.Contains(group)) return;
            if (!_subscribedGroups.Remove(group)) return;
            group.Destroyed -= onDestroyed;
        }

        internal void UnsubscribeAll(Action onDestroyed)
        {
            foreach (TargetGroup group in _subscribedGroups)
            {
                group.Destroyed -= onDestroyed;
            }
            _subscribedGroups.Clear();
        }
    }
}
