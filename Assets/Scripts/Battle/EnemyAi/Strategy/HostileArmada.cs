using UnityEngine;
using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Battle.Entities;

namespace EmpireAtWar.Battle.EnemyAi
{
    /// <summary>
    /// Known hostile ships standing within one engagement radius of each other: where they are, what they weigh,
    /// where they move, and the team asset they move toward or stand at.
    /// </summary>
    public sealed class HostileArmada
    {
        /// <summary>
        /// Stable id: an armada that continues a previous one (within <see cref="HostileArmadaTracker.MATCH_DISTANCE"/>)
        /// keeps its id, a new one gets the next (P1b: an answer is committed to one armada by id).
        /// </summary>
        public int Id { get; internal set; }
        public ForceComposition Strength { get; } = new ForceComposition();
        public Vector3 Centre { get; internal set; }
        /// <summary>Movement of the centre in units per second, measured between samples.</summary>
        public Vector3 Velocity { get; internal set; }
        public int Ships { get; internal set; }
        /// <summary>The team asset the armada threatens; <see cref="ArmadaAssetKind.None"/> when it threatens none.</summary>
        public ArmadaAssetKind AssetKind { get; internal set; }
        public Vector3 AssetPosition { get; internal set; }
        public bool ThreatensAsset => AssetKind != ArmadaAssetKind.None;
        /// <summary>The armada threatens a station or zone the team still holds (not a recently lost zone).</summary>
        public bool ThreatensHeldAsset => AssetKind is ArmadaAssetKind.Station or ArmadaAssetKind.HeldZone;
        /// <summary>Capital, battlecruiser and dreadnought ships in the group.</summary>
        public float CapitalShips => Strength.Units(ShipClass.Capital) + Strength.Units(ShipClass.BattleCruiser) +
            Strength.Units(ShipClass.Dreadnought);

        internal Vector3 SampleCentre { get; set; }
        internal float SampleTime { get; set; }
    }
}
