using System.Collections.Generic;
using EmpireAtWar.Battle.Abilities;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Health;
using EmpireAtWar.Battle.Players;
using EmpireAtWar.Core;
using UnityEngine;

namespace EmpireAtWar.Battle.Combat
{
    /// <summary>
    /// Area damage of a hardpoint weapon's hit. It strikes the ships and structures on the target's team around the hit;
    /// the target itself, the shooter's side and squadrons take none.
    /// </summary>
    public sealed class WeaponBlast
    {
        private readonly IEntityLocator _entities;
        private readonly IPlayerRelations _relations;
        private readonly List<IEntity> _victims = new List<IEntity>();

        public WeaponBlast(IEntityLocator entities, IPlayerRelations relations)
        {
            _entities = entities;
            _relations = relations;
        }

        /// <param name="radius">Reach from <paramref name="center"/> to a victim's hull edge.</param>
        public void Detonate(IEntity target, Vector3 center, float damage, DamageType damageType, float radius)
        {
            // Damage can release entities, so the locator must not be enumerated while it is applied.
            _victims.Clear();
            foreach (IEntity entity in _entities.Entities)
            {
                if (entity == target || !_relations.IsAllied(entity.Owner, target.Owner) ||
                    entity.Status.IsDestroyed || !entity.Status.HasUnits || entity.Status.ShipClass.IsStrikecraft())
                {
                    continue;
                }

                Vector3 position = entity.GetFacade<IEntityTransformFacade>().Transform.position;
                if (PlanarGeometry.Distance(center, position) - ShipAbilityRange.FootprintRadius(entity) <= radius)
                {
                    _victims.Add(entity);
                }
            }

            foreach (IEntity victim in _victims)
            {
                if (!victim.Status.IsDestroyed && victim.TryGetFacade(out IDamageableFacade health))
                {
                    health.ApplyDamage(damage, damageType, GetNearestHardPointId(victim.Health(), center));
                }
            }
        }

        // The hardpoint facing the blast takes it; a wreck without live hardpoints takes it on the nearest dead one.
        private static int GetNearestHardPointId(IHealthModelObserver health, Vector3 center)
        {
            int nearestId = 0;
            bool isNearestLive = false;
            float nearestDistance = float.PositiveInfinity;
            foreach (IHardPointTarget hardPoint in health.GetShipUnits(HardPointType.Any))
            {
                bool isLive = !hardPoint.IsDestroyed;
                if (isNearestLive && !isLive)
                {
                    continue;
                }

                float distance = PlanarGeometry.DistanceSquared(center, hardPoint.Position);
                if (isLive == isNearestLive && distance >= nearestDistance)
                {
                    continue;
                }

                nearestId = hardPoint.Id;
                isNearestLive = isLive;
                nearestDistance = distance;
            }

            return nearestId;
        }
    }
}
