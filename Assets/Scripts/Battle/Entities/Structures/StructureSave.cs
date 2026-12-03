using EmpireAtWar.Battle.Entities.Squadrons;
using EmpireAtWar.Battle.Health;
using System;
using EmpireAtWar.Battle.Entities.DefendPlatforms;
using EmpireAtWar.Battle.Entities.MiningFacilities;
using EmpireAtWar.Battle.Entities.Structures;
using EmpireAtWar.Battle.Players;
using UnityEngine;

namespace EmpireAtWar.Battle.Entities.Structures
{
    /// <summary>One living station, mining facility or defense platform; its level follows the owner's station level.</summary>
    [Serializable]
    public sealed class StructureSave
    {
        [SerializeField] private long id;
        [SerializeField] private int owner;
        [SerializeField] private StructureKind kind;
        [SerializeField] private int type;
        [SerializeField] private Vector3 position;
        [SerializeField] private UnitHealthSave health;
        [SerializeField] private bool hasHangar;
        [SerializeField] private HangarSave hangar;
        [SerializeField] private float constructionProgress = 1f;
        [SerializeField] private float constructionBuildTime;
        // World yaw in degrees; saves written before it existed load at 0, the old fixed heading.
        [SerializeField] private float yaw;

        public long Id => id;
        public PlayerId Owner => new PlayerId(owner);
        public StructureKind Kind => kind;
        public FactionType StationFaction => (FactionType)type;
        public MiningFacilityType MiningFacilityType => (MiningFacilityType)type;
        public DefendPlatformType DefendPlatformType => (DefendPlatformType)type;
        public Vector3 Position => position;
        public Quaternion Rotation => Quaternion.Euler(0f, yaw, 0f);
        public UnitHealthSave Health => health;
        public float ConstructionProgress => constructionProgress;
        public float ConstructionBuildTime => constructionBuildTime;
        /// <summary>Null when the structure has no hangar.</summary>
        public HangarSave Hangar => hasHangar ? hangar : null;

        public static StructureSave Create(long id, PlayerId owner, StructureKind kind, int type, Vector3 position,
            UnitHealthSave health) => new StructureSave
        {
            id = id, owner = owner.Index, kind = kind, type = type, position = position, health = health
        };

        public StructureSave WithConstruction(float progress, float buildTime)
        {
            constructionProgress = progress;
            constructionBuildTime = buildTime;
            return this;
        }

        public StructureSave WithRotation(Quaternion rotation)
        {
            yaw = rotation.eulerAngles.y;
            return this;
        }

        public StructureSave WithHangar(HangarSave save)
        {
            hasHangar = true;
            hangar = save;
            return this;
        }
    }
}
