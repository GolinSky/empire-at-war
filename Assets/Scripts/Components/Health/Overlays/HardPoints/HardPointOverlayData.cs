using System;
using System.Collections.Generic;
using EmpireAtWar.Battle.Health;
using EmpireAtWar.Mvc;
using UnityEngine;
using UnityEngine.Serialization;

namespace EmpireAtWar.Components.Ship.Health.HardPointOverlay
{
    [CreateAssetMenu(fileName = nameof(HardPointOverlayData), menuName = "Data/Hard Point Overlay Data")]
    public sealed class HardPointOverlayData : Data
    {
        [field: SerializeField, Min(0f), Tooltip("Maximum battle camera height for hardpoint markers, in world units.")]
        [field: FormerlySerializedAs("<MaxVisibleDistance>k__BackingField")]
        public float MaxCameraHeight { get; private set; } = 1000f;

        [SerializeField] private List<HardPointOverlayEntry> entries = new List<HardPointOverlayEntry>();

        public HardPointOverlayEntry Get(HardPointType hardPointType)
        {
            foreach (HardPointOverlayEntry entry in entries)
            {
                if (entry.HardPointType == hardPointType)
                {
                    return entry;
                }
            }

            throw new InvalidOperationException(
                $"{nameof(HardPointOverlayData)} has no entry for {hardPointType}.");
        }
    }
}
