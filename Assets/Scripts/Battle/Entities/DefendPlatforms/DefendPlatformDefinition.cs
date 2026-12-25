using System;
using UnityEngine;

namespace EmpireAtWar.Battle.Entities.DefendPlatforms
{
    /// <summary>One defend platform: its identity, what it loads and the rules it switches on.</summary>
    [Serializable]
    public sealed class DefendPlatformDefinition
    {
        [Tooltip("Stable number in saves, network messages and faction rosters. Never change it.")]
        [SerializeField] private DefendPlatformType platformType;
        [Tooltip("Text id in request ids and logs. Never change it.")]
        [SerializeField] private string key;

        [Header("Addressables")]
        [SerializeField] private string dataAddress;
        [SerializeField] private string viewAddress;

        [Header("Rules")]
        [Tooltip("Units deploy at it and it is selected like a station.")]
        [SerializeField] private bool isProductionBase;
        [SerializeField] private bool hasBigExplosionSound;

        [Header("Tooltip")]
        [Tooltip("Only for a platform without a purchase row, which has no text there.")]
        [SerializeField] private string displayName;
        [SerializeField] private string description;

        public DefendPlatformType PlatformType => platformType;
        public string Key => key;
        public string DataAddress => dataAddress;
        public string ViewAddress => viewAddress;
        public bool IsProductionBase => isProductionBase;
        public bool HasBigExplosionSound => hasBigExplosionSound;
        public string DisplayName => displayName;
        public string Description => description;
    }
}
