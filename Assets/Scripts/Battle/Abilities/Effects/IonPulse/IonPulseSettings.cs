using EmpireAtWar.Battle.Entities.SpaceStations;
using EmpireAtWar.Battle.Navigation;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Health;
using System;
using UnityEngine;
using UnityEngine.Scripting.APIUpdating;

namespace EmpireAtWar.Battle.Abilities
{
    [Serializable]
    [MovedFrom(false, "EmpireAtWar.Services.ShipAbilities.Abilities", null, null)]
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

        public override HardPointType RequiredSubsystem => HardPointType.IonPulseCannon;
        // The pulse disables a capital ship, strips its shields and targets dreadnoughts first.
        public override UnitRole GrantedRoles => UnitRole.IonSpecialist | UnitRole.AntiCapital;

        public override float GetEffectDuration(float activeDuration) => disableDuration;

        // The hull cannot turn during the hyperspace arrival, so the pulse waits until the ship is in the battle.
        public bool IsReady(IAbilityCasterFacade caster) =>
            !(caster.Entity.TryGetFacade(out IShipArrivalFacade arrival) && arrival.IsArriving);

        public bool CanTarget(IAbilityCasterFacade caster, IEntity target) => !target.Status.ShipClass.IsStrikecraft();

        // Automatic order: station, then Dreadnought > BattleCruiser > Capital, then any other ship.
        public int GetTargetPriority(IEntity target)
        {
            if (target.IsPlayerBase()) return 4;
            return target.Status.ShipClass switch
            {
                ShipClass.Dreadnought => 3,
                ShipClass.BattleCruiser => 2,
                ShipClass.Capital => 1,
                _ => 0
            };
        }

        public override IShipAbility CreateAbility(ShipAbilityDependencies dependencies) =>
            new IonPulseAbility(this, dependencies.Entities, dependencies.Relations, dependencies.Session,
                dependencies.Effects);
    }
}
