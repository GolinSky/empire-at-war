using EmpireAtWar.Components.Ship.Health;
using EmpireAtWar.Entities.BaseEntity;
using EmpireAtWar.Entities.BaseEntity.EntityFacades;
using EmpireAtWar.Entities.Units;
using System;
using EmpireAtWar.ViewComponents.Weapon;
using UnityEngine;

namespace EmpireAtWar.Services.ShipAbilities.Abilities
{
    [Serializable]
    public sealed class IonPulseSettings : ShipAbilitySettings, IShipAbilityTargetRule, IShipAbilityReadiness,
        IShipAbilityTargetPriority
    {
        [SerializeField] private IonPulseVfx viewPrefab;
        [SerializeField] private float alignmentTolerance = 5f;
        [SerializeField] private float waveSpeed = 350f;
        [SerializeField] private float waveRadius = 60f;
        [SerializeField] private float waveThickness = 8f;
        [SerializeField] private float disableDuration = 10f;

        public IonPulseVfx ViewPrefab => viewPrefab;
        public float AlignmentTolerance => alignmentTolerance;
        public float WaveSpeed => waveSpeed;
        public float WaveRadius => waveRadius;
        public float WaveThickness => waveThickness;
        public float DisableDuration => disableDuration;

        internal override HardPointType RequiredSubsystem => HardPointType.IonPulseCannon;

        public override float GetEffectDuration(float activeDuration) => disableDuration;

        // The hull cannot turn during the hyperspace arrival, so the pulse waits until the ship is in the battle.
        public bool IsReady(IAbilityCasterFacade caster) =>
            !(caster.Entity.TryGetFacade(out IShipArrivalFacade arrival) && arrival.IsArriving);

        public bool CanTarget(IAbilityCasterFacade caster, IEntity target) => !target.HealthModel.ShipClass.IsStrikecraft();

        // Automatic order: station, then Dreadnought > BattleCruiser > Capital, then any other ship.
        public int GetTargetPriority(IEntity target)
        {
            if (target.IsPlayerBase()) return 4;
            return target.HealthModel.ShipClass switch
            {
                ShipClass.Dreadnought => 3,
                ShipClass.BattleCruiser => 2,
                ShipClass.Capital => 1,
                _ => 0
            };
        }

        public override IShipAbility CreateAbility(ShipAbilityDependencies dependencies) =>
            new IonPulseAbility(this, dependencies.Entities, dependencies.Relations, dependencies.Session);
    }
}
