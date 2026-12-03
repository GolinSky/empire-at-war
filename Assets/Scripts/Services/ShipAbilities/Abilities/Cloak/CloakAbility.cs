using EmpireAtWar.Components.Combat;
using EmpireAtWar.Entities.BaseEntity;
using EmpireAtWar.Entities.BaseEntity.EntityFacades;

namespace EmpireAtWar.Services.ShipAbilities.Abilities
{
    public sealed class CloakAbility : IStoppableShipAbility, IReplicaPersistentShipAbility
    {
        private CombatModifiers _modifiers;

        public void Start(IAbilityCasterFacade caster, ShipAbilityDefinition definition, IEntity target)
        {
            _modifiers = caster.Modifiers;
            _modifiers.SetCloaked(true);
        }

        public void Stop() => _modifiers.SetCloaked(false);
    }
}
