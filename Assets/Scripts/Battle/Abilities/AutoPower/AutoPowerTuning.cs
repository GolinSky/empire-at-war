using System;
using EmpireAtWar.Battle.Entities;
using UnityEngine;

namespace EmpireAtWar.Battle.Abilities
{
    [Serializable]
    public sealed class AutoPowerTuning
    {
        [SerializeField] private float decisionInterval = 0.5f;
        [SerializeField] private int castersPerFrame = 4;
        [SerializeField] private float shieldLossWindow = 3f;
        [SerializeField] private float heavyShieldLoss = 0.25f;
        [SerializeField] private float lowShields = 0.6f;
        // Below this, with a hostile warship in radar range, Shields fire at once (round 5, E11).
        [SerializeField] private float shieldBoostBelow = 0.4f;
        [SerializeField] private float lastStandHull = 0.35f;
        [SerializeField] private int confirmationChecks = 2;
        [SerializeField] private float manualActionDelay = 2f;
        [SerializeField] private float lastStandForceRatio = 1.5f;
        // Force is current profile DPS against the caster's class. The reference ship's DPS is one unit.
        [SerializeField] private float minimumCorvetteForce = 0.5f;
        [Tooltip("The corvette whose DPS is one unit of force.")]
        [SerializeField] private ShipType referenceShip;

        public float DecisionInterval => decisionInterval;
        public int CastersPerFrame => castersPerFrame;
        public float ShieldLossWindow => shieldLossWindow;
        public float HeavyShieldLoss => heavyShieldLoss;
        public float LowShields => lowShields;
        public float ShieldBoostBelow => shieldBoostBelow;
        public float LastStandHull => lastStandHull;
        public int ConfirmationChecks => confirmationChecks;
        public float ManualActionDelay => manualActionDelay;
        public float LastStandForceRatio => lastStandForceRatio;
        public float MinimumCorvetteForce => minimumCorvetteForce;
        public ShipType ReferenceShip => referenceShip;
    }
}
