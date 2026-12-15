using System;
using UnityEngine;

namespace EmpireAtWar.Battle.Entities.Ships
{
    [CreateAssetMenu(fileName = "ShipHeightTiersData", menuName = "Data/ShipHeightTiersData")]
    public class ShipHeightTiersData : EmpireAtWar.Core.Data
    {
        [Tooltip("Added to every tier height.")]
        [SerializeField] private float offset = 50f;
        [SerializeField] private float lowest = -291f;
        [SerializeField] private float low = -204f;
        [SerializeField] private float lowMid = -118f;
        [SerializeField] private float mid = -72f;
        [SerializeField] private float highMid = -12f;
        [SerializeField] private float high = 15f;
        [SerializeField] private float highest = 30f;
        [SerializeField] private float deep = -391f;
        [Tooltip("Units per second a ship's height offset changes. Network limit: EntityKeyframeCodec.CLIMB_STEP " +
            "0.25 x sbyte = 31.75; faster climbs lag on online clients.")]
        [SerializeField] private float climbRate = 31.75f;

        public float ClimbRate => climbRate;

        public float GetHeight(ShipHeightTier tier)
        {
            return offset + GetTierHeight(tier);
        }

        private float GetTierHeight(ShipHeightTier tier)
        {
            switch (tier)
            {
                case ShipHeightTier.Lowest: return lowest;
                case ShipHeightTier.Low: return low;
                case ShipHeightTier.LowMid: return lowMid;
                case ShipHeightTier.Mid: return mid;
                case ShipHeightTier.HighMid: return highMid;
                case ShipHeightTier.High: return high;
                case ShipHeightTier.Highest: return highest;
                case ShipHeightTier.Deep: return deep;
                default: throw new ArgumentOutOfRangeException(nameof(tier), tier, null);
            }
        }
    }
}
