using System;
using UnityEngine;
using EmpireAtWar.Battle.Players;

namespace EmpireAtWar.Battle.Combat
{
    /// <summary>
    /// One weapon a hardpoint can mount: its place in the taxonomy plus an optional variant.
    /// Stats are never stored here; <see cref="WeaponProfileFactory"/> derives them from the rules.
    /// </summary>
    [Serializable]
    public sealed class WeaponDefinition
    {
        [SerializeField] private WeaponType weaponType;
        [Tooltip("Text id in telemetry, logs and editor lists.")]
        [SerializeField] private string key;
        [Tooltip("Player-facing weapon name, e.g. in the hardpoint tooltip.")]
        [SerializeField] private string displayName;

        [Header("Taxonomy")]
        [SerializeField] private WeaponFamily family;
        [SerializeField] private WeaponCaliber caliber;
        [SerializeField] private WeaponMount mount = WeaponMount.Single;

        [Header("Variant")]
        [SerializeField] private WeaponScope scope;
        [Tooltip("Owning faction when the scope is Faction.")]
        [SerializeField] private FactionType faction;
        [Tooltip("Owning unit data name (for example ISDII, XWing) when the scope is Unit.")]
        [SerializeField] private string unit;
        [SerializeField, Min(0f)] private float damageMultiplier = 1f;
        [SerializeField, Min(0.01f)] private float reloadMultiplier = 1f;
        [SerializeField, Min(0f)] private float rangeMultiplier = 1f;
        [Tooltip("Why this weapon differs from its archetype. Required when a multiplier is not 1.")]
        [SerializeField, TextArea] private string reason;

        [Header("Damage Override")]
        [Tooltip("Use this damage type (damage matrix row) instead of the family's.")]
        [SerializeField] private bool overrideDamageType;
        [SerializeField] private DamageType damageType;
        [Tooltip("Damage to the target's allies around each hit, before the damage matrix. Zero disables the blast.")]
        [SerializeField, Min(0f)] private float blastDamage;
        [Tooltip("Blast reach from the hit to a hull's edge in world units.")]
        [SerializeField, Min(0f)] private float blastRadius;

        [Header("Visual Override")]
        [Tooltip("Use this shot prefab, speed and size instead of the family's.")]
        [SerializeField] private bool overrideVisual;
        [SerializeField] private ShotEffect shotPrefab;
        [SerializeField] private BeamShot beamPrefab;
        [SerializeField, Min(0f)] private float projectileSpeed;
        [SerializeField] private Vector3 size = Vector3.one;
        [Tooltip("Use this bolt color instead of the family or faction color.")]
        [SerializeField] private bool overrideColor;
        [SerializeField] private Color color = Color.white;

        public WeaponType WeaponType => weaponType;
        public string Key => key;
        public string DisplayName => displayName;
        public WeaponFamily Family => family;
        public WeaponCaliber Caliber => caliber;
        public WeaponMount Mount => mount;
        public WeaponScope Scope => scope;
        public FactionType Faction => faction;
        public string Unit => unit;
        public float DamageMultiplier => damageMultiplier;
        public float ReloadMultiplier => reloadMultiplier;
        public float RangeMultiplier => rangeMultiplier;
        public string Reason => reason;
        public bool OverrideDamageType => overrideDamageType;
        public DamageType DamageType => damageType;
        public float BlastDamage => blastDamage;
        public float BlastRadius => blastRadius;
        public bool OverrideVisual => overrideVisual;
        public ShotEffect ShotPrefab => beamPrefab != null ? beamPrefab : shotPrefab;
        public BeamShot BeamPrefab => beamPrefab;
        public float ProjectileSpeed => projectileSpeed;
        public Vector3 Size => size;
        public bool OverrideColor => overrideColor;
        public Color Color => color;
    }
}
