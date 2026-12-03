using System;

namespace EmpireAtWar.Battle.EnemyAi
{
    /// <summary>Fixed fleet-job weight rules the fleet plan and its picker share.</summary>
    public static class EnemyFleetJobWeights
    {
        /// <summary>
        /// Fixed weight of the <see cref="FleetJob.Screen"/> job. Ship lasers and point defense stop few bombers
        /// (2026-12-01 battle: 44 Diamonds killed 12 wings), so the job is filled last and never raised.
        /// </summary>
        public const float SCREEN_JOB_WEIGHT = 0.5f;

        /// <summary>
        /// Bombers are answered with fighters and interceptors, not screen ships: a counter weight raised on
        /// <see cref="FleetJob.Screen"/> moves to <see cref="FleetJob.FighterCover"/> and Screen drops to
        /// <see cref="SCREEN_JOB_WEIGHT"/>. Call after the last <see cref="EnemyFleetPlanModel.RaiseJobWeight"/>.
        /// </summary>
        public static void PreferFightersOverScreen(float[] jobWeights)
        {
            jobWeights[(int)FleetJob.FighterCover] =
                Math.Max(jobWeights[(int)FleetJob.FighterCover], jobWeights[(int)FleetJob.Screen]);
            jobWeights[(int)FleetJob.Screen] = SCREEN_JOB_WEIGHT;
        }
    }
}
