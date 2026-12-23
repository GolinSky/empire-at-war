using System.Collections.Generic;
using EmpireAtWar.Battle.Abilities;
using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Entities.Squadrons;
using EmpireAtWar.Battle.Health;
using EmpireAtWar.Battle.Vision;
using UnityEngine;

namespace EmpireAtWar.Battle.Entities.Ships
{
    [CreateAssetMenu(fileName = "ShipData", menuName = "Data/ShipData")]
    public class ShipData : EmpireAtWar.Core.Data, IShipData,
        IShipMoveData, IHealthData, IRadarData, IHangarData
    {
        [Header("Ship Settings")]
        [field: SerializeField] public float MinMoveCoefficient { get; private set; }

        [Tooltip("Explicit Attack orders use the reach of surviving missile and torpedo hardpoints.")]
        [SerializeField] private bool usesArtilleryStandoff;
        public bool UsesArtilleryStandoff => usesArtilleryStandoff;

        [Header("Battle Marker")]
        [Tooltip("Shows this ship's icon above its hull in battle.")]
        [field: SerializeField] public bool ShowBattleMarker { get; private set; }

        [Header("Fog Visibility")]
        [Tooltip("Baked root-local XZ hull outline. Vision overlapping any part reveals the whole ship.")]
        [SerializeField] private Vector2[] visionHull = System.Array.Empty<Vector2>();
        public IReadOnlyList<Vector2> VisionHull => visionHull;

        [Header("Movement Settings")]
        [field: SerializeField] public float Speed { get; private set; }
        [SerializeField] private ShipHeightTiersData heightTiers;
        [field: SerializeField] public ShipHeightTier HeightTier { get; private set; }
        [Tooltip("Baked by Tools/Ships/Bake Hull Heights. Lowest visible hull point relative to the ship height.")]
        [field: SerializeField] public float HullBottom { get; private set; }
        [Tooltip("Baked by Tools/Ships/Bake Hull Heights. Highest visible hull point relative to the ship height.")]
        [field: SerializeField] public float HullTop { get; private set; }
        [Tooltip("Baked by Tools/Ships/Bake Hull Heights. Farthest visible hull point fore or aft of the ship's center.")]
        [field: SerializeField] public float HullHalfLength { get; private set; }
        [Tooltip("Baked by Tools/Ships/Bake Hull Heights. Farthest visible hull point to either side of the center.")]
        [field: SerializeField] public float HullHalfWidth { get; private set; }
        public float Height => heightTiers.GetHeight(HeightTier);
        public float ClimbRate => heightTiers.ClimbRate;
        [field: SerializeField] public float RotationSpeed { get; private set; }
        [field: SerializeField] public float TurnAcceleration { get; private set; }
        [field: SerializeField] public float HyperSpaceDuration { get; private set; }
        [field: SerializeField] public float BodyRotationMaxAngle { get; private set; }
        [field: SerializeField] public float NavigationRadius { get; private set; } = 8f;
        [Tooltip("Routes straight through asteroids, rocks and stations; hazards still add travel cost.")]
        [field: SerializeField] public bool IgnoresMapObstacles { get; private set; }

        [Header("Destruction Settings")]
        [Tooltip("Seconds the dead ship stays under its explosion before it is removed.")]
        [field: SerializeField, Min(0f)] public float DestroyDelay { get; private set; } = 0.35f;
        [Tooltip("Optional. Empty = the ship is only removed; set = a breaking wreck replaces it.")]
        [field: SerializeField] public UnitWreckData Wreck { get; private set; }

        [Header("Health Settings")]
        [field: SerializeField] public ShipClass ShipClass { get; private set; }
        [field: SerializeField] public float Hull { get; private set; }
        [field: SerializeField] public float Shields { get; private set; }
        [SerializeField] private ShipShieldRegenTiersData shieldRegenTiers;
        [Tooltip("Regeneration tier; the ship's own class unless it is balanced on another class's regeneration.")]
        [field: SerializeField] public ShieldRegenTier ShieldRegenTier { get; private set; }
        [Tooltip("Per-ship scale on the tier's regeneration (1 = the tier value).")]
        [field: SerializeField, Min(0f)] public float ShieldRegenMultiplier { get; private set; } = 1f;
        public float ShieldRegenerateValue => shieldRegenTiers.GetRegenerateValue(ShieldRegenTier) * ShieldRegenMultiplier;
        [field: SerializeField] public float ShieldRegenerateDelay { get; private set; }
        [Tooltip("Scales the hull share this ship's hardpoints split (1 = the shared budget).")]
        [field: SerializeField, Min(1f)] public float HardPointBudgetMultiplier { get; private set; } = 1f;
        public bool UsesHullHardPointBudget => true;
        public IReadOnlyList<HardPointHealth> HardPointHealth => System.Array.Empty<HardPointHealth>();

        [Header("Radar Settings")]
        [field: SerializeField] public float Range { get; private set; }
        [field: SerializeField] public float Delay { get; private set; }

        [Header("Abilities")]
        [SerializeField] private List<ShipAbilityId> abilities = new List<ShipAbilityId>();
        public IReadOnlyList<ShipAbilityId> Abilities => abilities;

        [Header("Hangar")]
        [Tooltip("Squadron bays; a ship with bays needs a HangarComponent on its view prefab.")]
        [SerializeField] private List<HangarBay> hangarBays = new List<HangarBay>();
        [Tooltip("Max squadrons active simultaneously across all bays; 0 disables launches, -1 uses per-bay limits only.")]
        [field: SerializeField, Min(-1)] public int HangarMaxActive { get; private set; } = -1;
        [field: SerializeField] public float HangarInitialDelay { get; private set; } = 4f;
        [field: SerializeField] public float HangarLaunchInterval { get; private set; } = 8f;
        public IReadOnlyList<HangarBay> HangarBays => hangarBays;

        [Header("Weapons")]
        [Tooltip("Scales every hit of this ship's weapons (1 = the weapon data). Dreadnoughts use it to outgun battlecruisers.")]
        [field: SerializeField, Min(0f)] public float WeaponDamageMultiplier { get; private set; } = 1f;

        [Header("AI Combat Profile")]
        [Tooltip("Baked by Tools/AI/Bake Weapon Loadouts from the view prefab's WeaponComponent hardpoints.")]
        [SerializeField] private List<WeaponLoadoutEntry> weaponLoadout = new List<WeaponLoadoutEntry>();
        public IReadOnlyList<WeaponLoadoutEntry> WeaponLoadout => weaponLoadout;

        [Header("AI Roles")]
        [Tooltip("Proposed by Tools/AI/Propose Ship Roles from class medians and the weapon loadout; reviewed by hand.")]
        [SerializeField] private UnitRole roles;
        public UnitRole Roles => roles;
    }
}
