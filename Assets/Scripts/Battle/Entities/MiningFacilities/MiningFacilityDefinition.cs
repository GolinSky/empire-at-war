using System;
using UnityEngine;

namespace EmpireAtWar.Battle.Entities.MiningFacilities
{
    /// <summary>One mining facility: its identity, what it loads and the rules it switches on.</summary>
    [Serializable]
    public sealed class MiningFacilityDefinition
    {
        [Tooltip("Stable number in saves, network messages and faction rosters. Never change it.")]
        [SerializeField] private MiningFacilityType facilityType;
        [Tooltip("Text id in request ids and logs. Never change it.")]
        [SerializeField] private string key;

        [Header("Addressables")]
        [SerializeField] private string dataAddress;
        [SerializeField] private string viewAddress;

        [Header("Rules")]
        [Tooltip("The facility whose purchase row gives the price, name and build time; normally itself.")]
        [SerializeField] private MiningFacilityType purchasedAs;
        [Tooltip("Income is a share of the map's mining pool instead of the income in its data.")]
        [SerializeField] private bool paysPoolShare;
        [Tooltip("Mark on the minimap; None keeps the mark of a mining facility.")]
        [SerializeField] private MiniMapKind miniMapKind;

        public MiningFacilityType FacilityType => facilityType;
        public string Key => key;
        public string DataAddress => dataAddress;
        public string ViewAddress => viewAddress;
        public MiningFacilityType PurchasedAs => purchasedAs;
        public bool PaysPoolShare => paysPoolShare;
        public MiniMapKind MiniMapKind => miniMapKind;
    }
}
