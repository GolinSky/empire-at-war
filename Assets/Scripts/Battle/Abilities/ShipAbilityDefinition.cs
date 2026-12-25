using System;
using EmpireAtWar.Utils;
using EmpireAtWar.Core;
using UnityEngine;

namespace EmpireAtWar.Battle.Abilities
{
    [Serializable]
    public sealed class ShipAbilityDefinition
    {
        [Header("Identity")]
        [Tooltip("Text id in telemetry, logs and error texts. Never change it; the number saves and the network carry is this row's key.")]
        [SerializeField] private string key;
        [Header("Ui")]
        [SerializeField] private Sprite icon;
        [SerializeField] private string displayName;
        [SerializeField, TextArea] private string description;
        [Header("Timing")]
        [SerializeField] private float duration;
        [SerializeField] private float recoveryDelay;
        [SerializeField] private bool canCancel;
        [SerializeField] private bool isToggle;
        [Header("Targeting")]
        [SerializeField] private bool requiresEnemyTarget;
        [SerializeField] private float range;
        [Header("Auto Power")]
        [SerializeField] private AutoPowerRole autoPower;
        [SerializeField, Min(0f)] private float autoUseStartDelay;
        [Header("Ability")]
        [SerializeReference, SubclassSelector] private ShipAbilitySettings settings;

        public string Key => key;
        public Sprite Icon => icon;
        public string DisplayName => displayName;
        public string Description => description;
        public float Duration => duration;
        public float RecoveryDelay => recoveryDelay;
        /// <summary>Game rules may end it early (Cloak on attack, Interdict on Retreat).</summary>
        public bool CanCancel => canCancel;
        /// <summary>
        /// For now owners (click again, auto power, AI) may end only toggles and the Interdict gravity well;
        /// other abilities run their full time.
        /// </summary>
        public bool CanPlayerCancel => canCancel && (isToggle || settings is { OwnerMayEnd: true });
        public bool IsToggle => isToggle;
        public bool RequiresEnemyTarget => requiresEnemyTarget;
        public float Range => range;
        public AutoPowerRole AutoPower => autoPower;
        /// <summary>Seconds after auto-power or the AI first sees the caster before they may start this ability; manual use is never delayed.</summary>
        public float AutoUseStartDelay => autoUseStartDelay;
        public ShipAbilitySettings Settings => settings;
    }
}
