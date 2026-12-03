using EmpireAtWar.Battle.Combat;
using System;
using EmpireAtWar.Battle.Abilities;
using EmpireAtWar.Battle.Entities;
using UnityEngine;

namespace EmpireAtWar.Battle.Abilities
{
    [Serializable]
    public sealed class SuperWeaponStunSave
    {
        [SerializeField] private long targetId;
        [SerializeField] private CombatStatModifier modifier;
        [SerializeField] private float timeLeft;

        public long TargetId => targetId;

        public static SuperWeaponStunSave From(SuperWeaponStun stun) => new SuperWeaponStunSave
        {
            targetId = stun.Target.Id,
            modifier = stun.Modifier,
            timeLeft = stun.TimeLeft
        };

        public SuperWeaponStun Restore(IEntityLocator entities)
        {
            IEntity target = entities.GetEntity(targetId);
            return new SuperWeaponStun(target, target.GetFacade<ICombatModifiersFacade>().Modifiers, modifier, timeLeft);
        }
    }
}
