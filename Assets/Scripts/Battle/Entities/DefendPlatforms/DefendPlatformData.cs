using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Health;
using EmpireAtWar.Core;
using System.Collections.Generic;
using UnityEngine;

namespace EmpireAtWar.Battle.Entities.DefendPlatforms
{
    [CreateAssetMenu(fileName = nameof(DefendPlatformData), menuName = "Data/DefendPlatformData")]
    public class DefendPlatformData : Data
    {
        [field: SerializeField] public EntityComponentData ComponentData { get; private set; }
        [field: SerializeField] public float Income { get; private set; }
        [SerializeField] private List<WeaponLoadoutEntry> weaponLoadout = new List<WeaponLoadoutEntry>();
        public IReadOnlyList<WeaponLoadoutEntry> WeaponLoadout => weaponLoadout;
        [Tooltip("Optional. Empty = the platform is only removed; set = a breaking wreck replaces it.")]
        [field: SerializeField] public UnitWreckData Wreck { get; private set; }
        [Tooltip("Optional. Set = the platform repairs allied ships and structures in range.")]
        [field: SerializeField] public RepairProfile RepairProfile { get; private set; }
    }
}
