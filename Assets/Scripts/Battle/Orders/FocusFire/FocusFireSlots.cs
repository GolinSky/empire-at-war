using System;
using System.Collections.Generic;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Players;

namespace EmpireAtWar.Battle.Orders
{
    /// <summary>
    /// Battle-wide slot registry. Claims are keyed by entity id and dropped when the attacker or the target leaves the
    /// battle; a destroyed holder stops counting at once. Runs where unit states run (the authority).
    /// </summary>
    public sealed class FocusFireSlots : IFocusFireSlots, IDisposable
    {
        private readonly IEntityLocator _locator;
        private readonly IPlayerRelations _relations;
        private readonly IFocusFireCaps _caps;
        private readonly Dictionary<long, IEntity> _claimedTargets = new Dictionary<long, IEntity>();
        private readonly Dictionary<long, List<IEntity>> _holders = new Dictionary<long, List<IEntity>>();
        private readonly Dictionary<PlayerId, int> _shipsByOwner = new Dictionary<PlayerId, int>();

        /// <summary>P4: share of a team's ships that may hold one target when that beats the class cap.</summary>
        public const float FLEET_SHARE = 0.2f;

        public event Action<IEntity> Changed;

        public FocusFireSlots(IEntityLocator locator, IPlayerRelations relations, IFocusFireCaps caps)
        {
            _locator = locator;
            _relations = relations;
            _caps = caps;
            _locator.EntityAdded += HandleEntityAdded;
            _locator.EntityRemoved += HandleEntityRemoved;
        }

        public void Dispose()
        {
            _locator.EntityAdded -= HandleEntityAdded;
            _locator.EntityRemoved -= HandleEntityRemoved;
        }

        public int GetCap(IEntity target, bool isSquadron) => _caps.GetCap(target, isSquadron);

        public int CountHolders(PlayerId team, IEntity target, bool isSquadron)
        {
            if (!_holders.TryGetValue(target.Id, out List<IEntity> holders)) return 0;
            int count = 0;
            foreach (IEntity holder in holders)
                if (!holder.Status.IsDestroyed && holder.Status.HasUnits &&
                    holder.IsSquadron() == isSquadron && _relations.IsAllied(team, holder.Owner)) count++;
            return count;
        }

        public int FreeSlots(PlayerId team, IEntity target, bool isSquadron)
        {
            int cap = GetTeamCap(team, target, isSquadron);
            if (cap == FocusFireCaps.UNLIMITED) return int.MaxValue;
            return Math.Max(0, cap - CountHolders(team, target, isSquadron));
        }

        public bool Holds(IEntity attacker, IEntity target) =>
            _claimedTargets.TryGetValue(attacker.Id, out IEntity held) && held.Id == target.Id;

        public bool HasSlotFor(IEntity attacker, IEntity target) =>
            Holds(attacker, target) || FreeSlots(attacker.Owner, target, attacker.IsSquadron()) > 0;

        public bool TryClaim(IEntity attacker, IEntity target)
        {
            if (Holds(attacker, target)) return true;
            Release(attacker.Id);
            if (FreeSlots(attacker.Owner, target, attacker.IsSquadron()) == 0) return false;
            _claimedTargets[attacker.Id] = target;
            if (!_holders.TryGetValue(target.Id, out List<IEntity> holders))
                _holders[target.Id] = holders = new List<IEntity>();
            holders.Add(attacker);
            Changed?.Invoke(target);
            return true;
        }

        public void Release(long attackerId)
        {
            if (!_claimedTargets.Remove(attackerId, out IEntity target)) return;
            List<IEntity> holders = _holders[target.Id];
            for (int i = holders.Count - 1; i >= 0; i--)
                if (holders[i].Id == attackerId) holders.RemoveAt(i);
            if (holders.Count == 0) _holders.Remove(target.Id);
            Changed?.Invoke(target);
        }

        public void CopyHeldTargets(List<IEntity> destination)
        {
            destination.Clear();
            foreach (IEntity target in _claimedTargets.Values)
                if (!destination.Contains(target)) destination.Add(target);
        }

        private void HandleEntityRemoved(IEntity entity)
        {
            if (entity.IsShip() && _shipsByOwner.TryGetValue(entity.Owner, out int ships))
                _shipsByOwner[entity.Owner] = Math.Max(0, ships - 1);
            Release(entity.Id);
            if (!_holders.Remove(entity.Id, out List<IEntity> holders)) return;
            foreach (IEntity holder in holders) _claimedTargets.Remove(holder.Id);
            Changed?.Invoke(entity);
        }

        private void HandleEntityAdded(IEntity entity)
        {
            if (!entity.IsShip()) return;
            _shipsByOwner.TryGetValue(entity.Owner, out int ships);
            _shipsByOwner[entity.Owner] = ships + 1;
        }

        /// <summary>
        /// P4 (user 2026-12-06): a team's ship slots on one target grow with its fleet, at least
        /// <see cref="FLEET_SHARE"/> of the team's (allies included) ships; the class cap stays the floor. Both sides
        /// get the same rule. Squadron slots keep the class cap.
        /// </summary>
        private int GetTeamCap(PlayerId team, IEntity target, bool isSquadron)
        {
            int cap = GetCap(target, isSquadron);
            if (cap == FocusFireCaps.UNLIMITED || isSquadron) return cap;
            int teamShips = 0;
            foreach (KeyValuePair<PlayerId, int> owner in _shipsByOwner)
                if (_relations.IsAllied(team, owner.Key)) teamShips += owner.Value;
            return Math.Max(cap, (int)Math.Ceiling(teamShips * FLEET_SHARE));
        }
    }
}
