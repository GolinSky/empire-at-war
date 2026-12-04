using EmpireAtWar.Battle.Health;
using EmpireAtWar.Battle.Entities.SpaceStations;
using System.Collections.Generic;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Flow;
using EmpireAtWar.Battle.Orders;
using EmpireAtWar.Core;
using EmpireAtWar.Lifecycle;
using UnityEngine;

namespace EmpireAtWar.Battle.Abilities
{
    /// <summary>
    /// The one place that picks the target of an automatic targeted ability, for every owner's ships.
    /// A target the player chose always wins: an open target pick or a cast order blocks the automatic start, and an
    /// attack-order target in range is used as it is. Otherwise the ability picks by its own ranking among the
    /// targets <see cref="AbilityTargetClaims"/> still leaves free, so ships do not stack on one target.
    /// </summary>
    public sealed class AbilityTargetCoordinator : ILateDisposable
    {
        private readonly IEntityLocator _entities;
        private readonly ShipAbilityService _abilities;
        private readonly AutoPowerCombatSnapshot _combat;
        private readonly BattleClock _clock;
        private readonly AbilityTargetClaims _claims = new AbilityTargetClaims();
        // A picked target stays reserved across the confirming check and the activation request.
        private readonly float _reservationSeconds;

        public AbilityTargetCoordinator(IEntityLocator entities, ShipAbilityService abilities,
            AutoPowerCombatSnapshot combat, ShipAbilityCatalog catalog, BattleClock clock)
        {
            _entities = entities;
            _abilities = abilities;
            _combat = combat;
            _clock = clock;
            _reservationSeconds = catalog.AutoPower.DecisionInterval * 2f;
            _abilities.StateChanged += HandleStateChanged;
            _entities.EntityRemoved += HandleRemoved;
        }

        public void LateDispose()
        {
            _abilities.StateChanged -= HandleStateChanged;
            _entities.EntityRemoved -= HandleRemoved;
        }

        /// <summary>The target this slot may start on now, or null to wait.</summary>
        public IEntity FindTarget(IAbilityCasterFacade caster, ShipAbilitySlot slot)
        {
            ShipAbilityDefinition definition = slot.Definition;
            IUnitOrderObserverFacade order = caster.Entity.GetFacade<IUnitOrderObserverFacade>();
            // The ship is flying to a target the player picked for an ability, or the player is picking one now.
            if (order.CurrentOrder == UnitOrderType.UseAbility || IsPickingTarget(caster, slot)) return null;
            IEntity ordered = order.CurrentOrder == UnitOrderType.Attack ? order.AttackTarget : null;
            // Online clients read the host's attack target from the replicated order (UnitOrderStateMessage).
            if (ordered != null && _combat.IsLive(ordered) && _abilities.CanTarget(caster, definition, ordered))
            {
                if (ShipAbilityRange.IsInRange(caster, ordered, definition.Range)) return Reserve(caster, slot, ordered);
                if (definition.Settings is { WaitsForOrderedTarget: true }) return null;
            }
            IEntity target = FindFreeTarget(caster, slot);
            return target == null ? null : Reserve(caster, slot, target);
        }

        // Highest rank in range, then the nearest. Ranked abilities may open on stations; the others take ships
        // before strikecraft. A ship that is not an anti-strikecraft escort never opens on strikecraft: Assault
        // ordered a Heavy Dreadnought onto Coyote bombers and turned its hull 132° (battle 2026-12-01 19:07).
        private IEntity FindFreeTarget(IAbilityCasterFacade caster, ShipAbilitySlot slot)
        {
            ShipAbilityDefinition definition = slot.Definition;
            var priority = definition.Settings as IShipAbilityTargetPriority;
            AbilityTargetSharing sharing = definition.Settings is { } settings
                ? settings.TargetSharing : AbilityTargetSharing.Shared;
            float now = _clock.Elapsed;
            IEntity target = null;
            int best = int.MinValue;
            float nearest = float.PositiveInfinity;
            foreach ((IEntity entity, Vector3 position) in
                     _combat.CollectTargets(caster, definition.Range, includeStations: priority != null))
            {
                if (!ShipAbilityRange.IsInRange(caster, entity, definition.Range) ||
                    IsTaken(sharing, slot, entity, now) || !_abilities.CanTarget(caster, definition, entity) ||
                    !caster.PicksStrikecraft && entity.Status.ShipClass.IsStrikecraft()) continue;
                int rank = priority != null ? priority.GetTargetPriority(entity)
                    : entity.Status.ShipClass.IsStrikecraft() ? 0 : 1;
                float distance = PlanarGeometry.Distance(caster.WorldPosition, position);
                if (rank < best || rank == best && distance >= nearest) continue;
                target = entity;
                best = rank;
                nearest = distance;
            }
            return target;
        }

        private bool IsTaken(AbilityTargetSharing sharing, ShipAbilitySlot slot, IEntity target, float now)
        {
            switch (sharing)
            {
                case AbilityTargetSharing.Exclusive:
                    return _claims.IsTaken(target.Id, slot, now);
                case AbilityTargetSharing.UntilLethal:
                    // Stations and structures take every beam; a ship only what its shields and hull still need.
                    return !target.IsPlayerBase() && target.Status.ShipClass != ShipClass.Structure &&
                        _claims.ClaimedDamage(target.Id, slot, now) >= target.Health().Hull + target.Health().Shields;
                default:
                    return false;
            }
        }

        private IEntity Reserve(IAbilityCasterFacade caster, ShipAbilitySlot slot, IEntity target)
        {
            float now = _clock.Elapsed;
            _claims.Reserve(slot, caster.Entity.Id, target.Id, EstimateDamage(slot.Definition, target), now,
                now + _reservationSeconds);
            return target;
        }

        private bool IsPickingTarget(IAbilityCasterFacade caster, ShipAbilitySlot slot)
        {
            if (!_abilities.IsWaitingForTarget || _abilities.PendingAbilityId != slot.Id) return false;
            IReadOnlyList<IEntity> casters = _abilities.PendingCasters;
            for (int i = 0; i < casters.Count; i++)
                if (casters[i] == caster.Entity) return true;
            return false;
        }

        // Every start and stop passes here, manual and replicated ones included.
        private void HandleStateChanged(ShipAbilitySlot slot)
        {
            if (slot.State == ShipAbilityState.Active && slot.RunningAbility is ITargetedShipAbility targeted)
                _claims.Claim(slot, slot.Owner.Entity.Id, targeted.Target.Id,
                    EstimateDamage(slot.Definition, targeted.Target));
            else
                _claims.Release(slot);
        }

        private void HandleRemoved(IEntity entity) => _claims.ReleaseEntity(entity.Id);

        private static float EstimateDamage(ShipAbilityDefinition definition, IEntity target) =>
            definition.Settings is IShipAbilityDamageEstimate estimate ? estimate.EstimateDamage(target) : 0f;
    }
}
