using System;
using UnityEngine;
using EmpireAtWar.Core;

namespace EmpireAtWar.Battle.EnemyAi
{
    /// <summary>Units per job in one AI fleet wave of each budget tier, shared by every faction.</summary>
    [CreateAssetMenu(fileName = nameof(FleetTemplatesData), menuName = "Data/AI/FleetTemplatesData")]
    public sealed class FleetTemplatesData : Data, IFleetTemplates
    {
        [Tooltip("Seconds of income added to the money for the wave budget that picks the tier.")]
        [SerializeField, Min(0f)] private float waveSeconds = 120f;
        [Tooltip("Seconds of income a ship job waits for a Quality or Standard entry before it takes a Cheap one.")]
        [SerializeField, Min(0f)] private float standardWaitSeconds = 30f;
        [Tooltip("The wait for a better grade from the late station level on.")]
        [SerializeField, Min(0f)] private float standardWaitSecondsLate = 90f;
        [Tooltip("Station level from which the late wait applies.")]
        [SerializeField, Min(1)] private int lateStationLevel = 4;
        [SerializeField] private Template poor = new Template();
        [SerializeField] private Template medium = new Template();
        [SerializeField] private Template rich = new Template();

        public float WaveSeconds => waveSeconds;
        public float StandardWaitSeconds => standardWaitSeconds;
        public float StandardWaitSecondsLate => standardWaitSecondsLate;
        public int LateStationLevel => lateStationLevel;

        public int GetCount(FleetBudgetTier tier, FleetJob job) => tier switch
        {
            FleetBudgetTier.Poor => poor.Get(job),
            FleetBudgetTier.Medium => medium.Get(job),
            FleetBudgetTier.Rich => rich.Get(job),
            _ => throw new ArgumentOutOfRangeException(nameof(tier))
        };

        [Serializable]
        private sealed class Template
        {
            [SerializeField, Min(0)] private int anchor;
            [SerializeField, Min(0)] private int capitalCarrier;
            [SerializeField, Min(0)] private int lightCarrier;
            [SerializeField, Min(0)] private int line;
            [SerializeField, Min(0)] private int artillery;
            [SerializeField, Min(0)] private int screen;
            [Tooltip("Wings; owned carriers' bomber wings count.")]
            [SerializeField, Min(0)] private int bomberStrike;
            [Tooltip("Wings; owned carriers' fighter wings count.")]
            [SerializeField, Min(0)] private int fighterCover;
            [Tooltip("Per wave from wave 1 once the Anchor and CapitalCarrier jobs are full; at most what can still be bought; bought only when it fits after one loss of the largest ship.")]
            [SerializeField, Min(0)] private int superHeavy;
            [Tooltip("Special-ability ships per AI: a flat limit, not per wave; owned ships count in every job they hold.")]
            [SerializeField, Min(0)] private int support;

            public int Get(FleetJob job) => job switch
            {
                FleetJob.Anchor => anchor,
                FleetJob.CapitalCarrier => capitalCarrier,
                FleetJob.LightCarrier => lightCarrier,
                FleetJob.Line => line,
                FleetJob.Artillery => artillery,
                FleetJob.Screen => screen,
                FleetJob.BomberStrike => bomberStrike,
                FleetJob.FighterCover => fighterCover,
                FleetJob.SuperHeavy => superHeavy,
                FleetJob.Support => support,
                _ => throw new ArgumentOutOfRangeException(nameof(job))
            };
        }
    }
}
