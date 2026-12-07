using EmpireAtWar.Battle.Navigation;
using EmpireAtWar.Battle.Orders;
using EmpireAtWar.Battle.Health;
using EmpireAtWar.Battle.Combat;
using System.Collections.Generic;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.Structures;
using EmpireAtWar.Battle.Flow;
using EmpireAtWar.Battle.Players;
using EmpireAtWar.Battle.Vision;
using EmpireAtWar.Core;
using UnityEngine;

namespace EmpireAtWar.Battle.Entities.Ships
{
    /// <summary>
    /// Damage clock and attacker checks for one ship. No unit records who hit it, so an attacker is a hostile that
    /// tracks the ship (order target or weapon list) with the ship inside its weapon range, the same rule the AI
    /// uses for station attackers.
    /// </summary>
    public sealed class ShipThreatSense : IShipThreatSense
    {
        public const float RECENT_DAMAGE_SECONDS = 3f;

        private readonly IEntityLocator _entities;
        private readonly long _entityId;
        private readonly ITeamContacts _teamContacts;
        private readonly IPlayerRelations _relations;
        private readonly PlayerId _owner;
        private readonly BattleClock _clock;
        private float _lastDamageTime = float.NegativeInfinity;

        public bool PicksStrikecraft { get; }

        public bool WasDamagedRecently => _clock.Elapsed - _lastDamageTime <= RECENT_DAMAGE_SECONDS;

        public ShipThreatSense(IDamageObserverFacade damage, IEntityLocator entities, long entityId,
            ITeamContacts teamContacts, IPlayerRelations relations, PlayerId owner, IShipData data, BattleClock clock)
        {
            PicksStrikecraft = ShipEngagement.PicksStrikecraft(data.Roles, data.ShipClass);
            _entities = entities;
            _clock = clock;
            _entityId = entityId;
            _teamContacts = teamContacts;
            _relations = relations;
            _owner = owner;
            // Same scope and lifetime as the health facade, so the handler never outlives it.
            damage.Damaged += RecordDamage;
        }

        public bool IsAttackingSelf(IEntity hostile)
        {
            if (!hostile.TryGetFacade(out IUnitCombatObserverFacade combat)) return false;
            IEntity self = _entities.GetEntity(_entityId);
            if (!combat.IsAttacking(self)) return false;
            Vector3 hostilePosition = hostile.GetFacade<IEntityTransformFacade>().Transform.position;
            Vector3 ownPosition = self.GetFacade<IEntityTransformFacade>().Transform.position;
            return PlanarGeometry.Distance(hostilePosition, ownPosition) <=
                   combat.WeaponRange + FootprintRadius(hostile) + FootprintRadius(self);
        }

        public bool IsAttackingTeamStation(IEntity hostile)
        {
            if (!hostile.TryGetFacade(out IUnitOrderObserverFacade orders)) return false;
            IEntity target = orders.AttackTarget;
            return target != null && !target.Status.IsDestroyed && !_relations.IsHostile(_owner, target.Owner) &&
                   target.TryGetFacade(out IStructureKindFacade structure) &&
                   (structure.Kind == StructureKind.SpaceStation || structure.Kind == StructureKind.SecondStation);
        }

        public bool IsAttackingTeamStrikecraft(IEntity hostile)
        {
            if (!hostile.TryGetFacade(out IUnitCombatObserverFacade combat)) return false;
            IEntity target = combat.Target;
            return target != null && !target.Status.IsDestroyed && target.Status.ShipClass.IsStrikecraft() &&
                   !_relations.IsHostile(_owner, target.Owner);
        }

        public void FillTeamVisibleHostiles(Vector3 center, float radius, List<IEntity> results) =>
            _teamContacts.FillVisibleHostiles(_owner, center, radius, results);

        private void RecordDamage() => _lastDamageTime = _clock.Elapsed;

        private static float FootprintRadius(IEntity entity) =>
            entity.TryGetFacade(out INavigationFootprintFacade footprint) ? footprint.NavigationRadius : 0f;
    }
}
