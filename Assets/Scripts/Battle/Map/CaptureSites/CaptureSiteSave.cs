using System;
using EmpireAtWar.Battle.Map;
using EmpireAtWar.Battle.Players;
using UnityEngine;

namespace EmpireAtWar.Battle.Map
{
    /// <summary>One capture site, matched by its index in the seeded map layout.</summary>
    [Serializable]
    public sealed class CaptureSiteSave
    {
        private const int NO_PLAYER = -1;

        [SerializeField] private int owner = NO_PLAYER;
        [SerializeField] private CaptureSiteState state;
        [SerializeField] private int capturingPlayer = NO_PLAYER;
        [SerializeField] private float captureProgress;
        [SerializeField] private SiteFacilityType facilityType;
        [SerializeField] private float constructionProgress;
        [SerializeField] private long facilityId;
        [SerializeField] private bool discovered;

        public PlayerId Owner => ToPlayer(owner);
        public CaptureSiteState State => state;
        public PlayerId CapturingPlayer => ToPlayer(capturingPlayer);
        public float CaptureProgress => captureProgress;
        public SiteFacilityType FacilityType => facilityType;
        public float ConstructionProgress => constructionProgress;
        /// <summary>The facility's entity id during construction and operation.</summary>
        public long FacilityId => facilityId;
        /// <summary>
        /// The local team had seen or owned the site. False in older saves and in host snapshots: each online player
        /// discovers sites alone.
        /// </summary>
        public bool Discovered => discovered;

        public static CaptureSiteSave Create(PlayerId owner, CaptureSiteState state, PlayerId capturingPlayer,
            float captureProgress, SiteFacilityType facilityType, float constructionProgress, long facilityId,
            bool discovered = false) =>
            new CaptureSiteSave
            {
                owner = FromPlayer(owner), state = state, capturingPlayer = FromPlayer(capturingPlayer),
                captureProgress = captureProgress, facilityType = facilityType,
                constructionProgress = constructionProgress, facilityId = facilityId, discovered = discovered
            };

        private static int FromPlayer(PlayerId player) => player.IsNone ? NO_PLAYER : player.Index;

        private static PlayerId ToPlayer(int index) => index == NO_PLAYER ? PlayerId.None : new PlayerId(index);
    }
}
