using System.Collections.Generic;
using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Battle.Entities;

namespace EmpireAtWar.Battle.Health
{
    public static class HealthLossEstimate
    {
        // Expected shield plus hull loss of one hit on a ship, so targets already receiving a killing volley can be
        // skipped. Mirrors HealthModel.ApplyDamage: damage taken modifier, shield overflow, structure damage scale,
        // hardpoint hull multiplier. Strikecraft are never tracked: their damage spreads over many small members.
        public static float EstimateLoss(TargetGroup attackData, IHardPointTarget hardPointModel, float damage,
            DamageType damageType, DamageMatrixData damageMatrix, bool fromStrikecraft)
        {
            if (attackData.TargetClass.IsStrikecraft()) return 0f;
            IHealthModelObserver target = attackData.TargetHealth;
            damage *= attackData.TargetEntity.GetFacade<ICombatModifiersFacade>().Modifiers.DamageTakenMultiplier;
            float shieldLoss = 0f;
            if (target.HasShields && !target.IsLostShieldGenerator && !damageMatrix.IsShieldPiercing(damageType))
            {
                float shieldMultiplier = damageMatrix.GetShipShieldMultiplier(damageType);
                float shieldDamage = damage * shieldMultiplier;
                if (shieldDamage <= target.Shields) return shieldDamage;
                shieldLoss = target.Shields;
                damage = (shieldDamage - target.Shields) / shieldMultiplier;
            }

            float structureScale = target.TakesFullStructureDamage
                ? 1f
                : damageMatrix.GetStructureDamageScale(damageType, attackData.TargetClass, fromStrikecraft);
            return shieldLoss + damage * damageMatrix.GetDamageMultiplier(damageType, attackData.TargetClass) *
                structureScale * GetHullDamageMultiplier(target, hardPointModel);
        }

        // A live installed hardpoint scales hull damage; hits spread from a dead one take the hull share; a locked one counts at 1.
        private static float GetHullDamageMultiplier(IHealthModelObserver target, IHardPointTarget hardPointModel)
        {
            IReadOnlyList<IReadOnlyHardPointModel> hardPoints = target.HardPointModels;
            if (hardPoints.Count == 0) return 1f;
            IReadOnlyHardPointModel hardPoint = hardPoints[hardPointModel.Id];
            if (hardPoint.IsInstalled && !hardPoint.IsDestroyed) return hardPoint.HullDamageMultiplier;
            return hardPoint.IsDestroyed && target.HasLiveHardPoints ? HealthModel.DEAD_HARDPOINT_HULL_SHARE : 1f;
        }
    }
}
