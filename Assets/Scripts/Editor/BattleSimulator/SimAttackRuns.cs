using System;
using System.Collections.Generic;
using System.Numerics;
using EmpireAtWar.Battle.Entities.Squadrons;

namespace EmpireAtWar.Editor.BattleSimulator
{
    /// <summary>
    /// Average seconds between a fighter's attack runs on a ship that holds still. Measured by flying the game's own
    /// <see cref="FighterManeuver"/> and <see cref="FighterKinematics"/> with the squadron's flight data, once per target size.
    /// </summary>
    public sealed class SimAttackRuns : IFighterFlightData
    {
        private const float MEASURE_SECONDS = 600f;
        private const float FRAME_SECONDS = 1f / 60f;
        private const int SEED = 1;

        private readonly Dictionary<float, float> _secondsByRadius = new Dictionary<float, float>();

        public float CruiseSpeed { get; }
        public float CombatSpeed { get; }
        public float Acceleration { get; }
        public float TurnRate { get; }
        public float MaxBankAngle { get; }
        public float BankResponse { get; }
        public float Height { get; }
        public float FormationSpacing { get; }
        public float LoiterRadius { get; }
        public float BreakDistance { get; }
        public float ExtendDistance { get; }

        // Copied: definitions outlive the draft copy of the squadron's data.
        public SimAttackRuns(IFighterFlightData flight)
        {
            CruiseSpeed = flight.CruiseSpeed;
            CombatSpeed = flight.CombatSpeed;
            Acceleration = flight.Acceleration;
            TurnRate = flight.TurnRate;
            MaxBankAngle = flight.MaxBankAngle;
            BankResponse = flight.BankResponse;
            Height = flight.Height;
            FormationSpacing = flight.FormationSpacing;
            LoiterRadius = flight.LoiterRadius;
            BreakDistance = flight.BreakDistance;
            ExtendDistance = flight.ExtendDistance;
        }

        public float GetSeconds(float targetRadius)
        {
            if (_secondsByRadius.TryGetValue(targetRadius, out float seconds)) return seconds;
            seconds = Measure(targetRadius);
            _secondsByRadius.Add(targetRadius, seconds);
            return seconds;
        }

        private float Measure(float targetRadius)
        {
            var maneuver = new FighterManeuver(SEED);
            var fighter = new FighterKinematics(new Vector3(0f, 0f, -(ExtendDistance + targetRadius)), Vector3.UnitZ, CombatSpeed);
            int runs = 1;
            for (float time = 0f; time < MEASURE_SECONDS; time += FRAME_SECONDS)
            {
                FighterManeuverPhase previous = maneuver.Phase;
                Vector3 steering = maneuver.Resolve(fighter.Position, fighter.Forward, Vector3.Zero, targetRadius, this, out float speed);
                // SquadronPilot counts a new run when the fighter turns back to the target.
                if (previous == FighterManeuverPhase.Extend && maneuver.Phase == FighterManeuverPhase.Approach) runs++;
                fighter.Step(steering, speed, this, FRAME_SECONDS);
            }
            return MEASURE_SECONDS / runs;
        }
    }
}
