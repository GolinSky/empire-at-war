using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Players;
using EmpireAtWar.Battle.Vision;
using UnityEngine;

namespace EmpireAtWar.Battle.Abilities
{
    public sealed class CompositeBeamAbility : SustainedBeamAbility
    {
        public CompositeBeamAbility(CompositeBeamSettings settings,
            ImpactEffects impactPresenter, WeaponsData weaponsData, IVisionService vision, IMatchSession session,
            AbilityEffectPool effects)
            : base(impactPresenter, weaponsData.GetProfile(KnownWeapons.COMPOSITE_BEAM), KnownDamageTypes.COMPOSITE_BEAM, settings.Damage,
                vision, session, effects)
        {
        }

        protected override Transform GetMuzzle(IAbilityCasterFacade caster) =>
            caster.Entity.GetFacade<ICompositeBeamFacade>().Muzzle;
    }
}
