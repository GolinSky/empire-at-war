using System;
using System.Collections.Generic;
using EmpireAtWar.Battle.Health;
using EmpireAtWar.Battle.Map;
using EmpireAtWar.Battle.Vision;
using UnityEngine;

namespace EmpireAtWar.Battle.Entities
{
    [Serializable]
    public sealed class EntityComponentData : IHealthData, IRadarData, IVisionData, ISpawnBlockerData
    {
        [Header("Destruction Settings")]
        [Tooltip("Seconds the dead unit stays under its explosion before it is removed.")]
        [field: SerializeField, Min(0f)] public float DestroyDelay { get; private set; } = 0.35f;

        [Header("Health Settings")]
        [field: SerializeField] public ShipClass ShipClass { get; private set; } = ShipClass.Structure;
        [field: SerializeField] public float Hull { get; private set; }
        [field: SerializeField] public float Shields { get; private set; }
        [field: SerializeField] public float ShieldRegenerateValue { get; private set; }
        [field: SerializeField] public float ShieldRegenerateDelay { get; private set; }
        [Tooltip("Split the hull budget across hardpoints like ships do (HardPointHealthSettings structure ratio). " +
                 "Off: hardpoints take the fixed per-type values below.")]
        [SerializeField] private bool useHullHardPointBudget;
        [SerializeField] private List<HardPointHealth> hardPointHealth = new List<HardPointHealth>();
        [Tooltip("Ignores DamageMatrixData's building damage scales and takes full damage (space stations).")]
        [SerializeField] private bool takesFullStructureDamage;
        public IReadOnlyList<HardPointHealth> HardPointHealth => hardPointHealth;
        public bool UsesHullHardPointBudget => useHullHardPointBudget;
        public bool TakesFullStructureDamage => takesFullStructureDamage;

        [Header("Radar Settings")]
        [Tooltip("Radius in which the structure detects enemies. Matches VisionRange.")]
        [field: SerializeField] public float Range { get; private set; }
        [field: SerializeField] public float Delay { get; private set; }

        [Header("Vision Settings")]
        [Tooltip("Fog of war radius this structure reveals for its team.")]
        [field: SerializeField, Min(0f)] public float VisionRange { get; private set; }

        [Header("Spawn Block Settings")]
        [Tooltip("Hostile reinforcements cannot arrive within this radius of the structure.")]
        [field: SerializeField, Min(0f)] public float SpawnBlockRadius { get; private set; }
    }
}
