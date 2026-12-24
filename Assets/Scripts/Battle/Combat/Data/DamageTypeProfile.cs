using System;
using UnityEngine;

namespace EmpireAtWar.Battle.Combat
{
    /// <summary>One row of the rock-paper-scissors matrix: how a damage type treats each ship class and shields.</summary>
    [Serializable]
    public sealed class DamageTypeProfile
    {
        [SerializeField] private DamageType damageType;
        [Tooltip("Text id in telemetry, logs and editor lists.")]
        [SerializeField] private string key;
        [Tooltip("Hull and hardpoint damage multiplier per target class.")]
        [SerializeField] private ShipClassValues damage;
        [Tooltip("Chance (0..1) that a shot hits a target of this class.")]
        [SerializeField] private ShipClassValues accuracy;

        [Tooltip("Damage multiplier applied to shields.")]
        [SerializeField] private float vsShield = 1f;

        [Tooltip("Additional shield damage multiplier for ships and structures.")]
        [SerializeField] private float shipShieldMultiplier = 1f;

        [Tooltip("Ignores shields and always damages hardpoints and hull.")]
        [SerializeField] private bool shieldPiercing;

        [Tooltip("Keeps full hull and hardpoint damage: the matrix's structure damage scale does not apply (superweapons).")]
        [SerializeField] private bool ignoresStructureScale;

        [Tooltip("Goes straight to a ship's hull: no shields, no hardpoints and no hull blast. The ability shows its own effect.")]
        [SerializeField] private bool strikesHullDirectly;

        [Tooltip("Laser guns: a squadron's laser shield multiplier applies to these hits.")]
        [SerializeField] private bool laser;

        public DamageType DamageType => damageType;
        public string Key => key;
        public ShipClassValues Damage => damage;
        public ShipClassValues Accuracy => accuracy;
        public float VsShield => vsShield;
        public float ShipShieldMultiplier => shipShieldMultiplier;
        public bool ShieldPiercing => shieldPiercing;
        public bool IgnoresStructureScale => ignoresStructureScale;
        public bool StrikesHullDirectly => strikesHullDirectly;
        public bool Laser => laser;
    }
}
