using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Players;
using EmpireAtWar.Battle.Vision;
using UnityEngine;

namespace EmpireAtWar.Battle.Abilities
{
    public sealed class SuperlaserAbility : SustainedBeamAbility
    {
        private readonly SuperlaserSettings _settings;

        public SuperlaserAbility(SuperlaserSettings settings,
            ImpactEffects impactPresenter, WeaponsData weaponsData, IVisionService vision, IMatchSession session,
            AbilityEffectPool effects)
            : base(impactPresenter, weaponsData.GetProfile(KnownWeapons.LASER_BEAM).WithColor(settings.BeamColor),
                settings.DamageType, settings.Damage, vision, session, effects)
        {
            _settings = settings;
        }

        protected override float GetTargetDamageMultiplier(IEntity target) => _settings.GetDamageMultiplier(target);

        // The ship's bound beam muzzle (Ship.compositeBeamMuzzle) sits on the spinal cannon's fire point.
        protected override Transform GetMuzzle(IAbilityCasterFacade caster) =>
            caster.Entity.GetFacade<ICompositeBeamFacade>().Muzzle;
    }
}
