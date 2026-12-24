using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Players;
using EmpireAtWar.Battle.Vision;
using UnityEngine;

namespace EmpireAtWar.Battle.Abilities
{
    public sealed class ProtonBeamAbility : SustainedBeamAbility
    {
        public ProtonBeamAbility(ProtonBeamSettings settings,
            ImpactEffects impactPresenter, WeaponsData weaponsData, IVisionService vision, IMatchSession session,
            AbilityEffectPool effects)
            : base(impactPresenter, weaponsData.GetProfile(KnownWeapons.LASER_BEAM).WithColor(settings.BeamColor),
                settings.DamageType, settings.Damage, vision, session, effects)
        {
        }

        protected override Transform GetMuzzle(IAbilityCasterFacade caster) =>
            caster.Entity.GetFacade<IEntityTransformFacade>().Transform;
    }
}
