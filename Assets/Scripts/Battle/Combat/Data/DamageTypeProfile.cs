using System;
using UnityEngine;

namespace EmpireAtWar.Battle.Combat
{
    /// <summary>One row of the rock-paper-scissors matrix: how a damage type treats each ship class and shields.</summary>
    [Serializable]
    public sealed class DamageTypeProfile
    {
        [SerializeField] private DamageType damageType;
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

        public DamageType DamageType => damageType;
        public ShipClassValues Damage => damage;
        public ShipClassValues Accuracy => accuracy;
        public float VsShield => vsShield;
        public float ShipShieldMultiplier => shipShieldMultiplier;
        public bool ShieldPiercing => shieldPiercing;
        public bool IgnoresStructureScale => ignoresStructureScale;
    }
}
