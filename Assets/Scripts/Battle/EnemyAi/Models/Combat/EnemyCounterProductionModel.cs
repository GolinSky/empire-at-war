using System;
using System.Collections.Generic;
using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Core;

namespace EmpireAtWar.Battle.EnemyAi
{
    /// <summary>
    /// Picks the unit that improves the matchup against the hostile force the most per credit.
    /// Counters fall out of the damage matrix: a unit that kills what threatens the fleet, or survives it,
    /// raises the advantage more than one that does not. The designer matchup table and a repeat penalty
    /// then shape the pick so the fleet stays varied. The penalty grows with the square root of the owned count:
    /// a linear one pushed the fleet into weak types it did not own yet.
    /// </summary>
    public sealed class EnemyCounterProductionModel : Model
    {
        /// <summary>Smallest log-advantage gain worth a purchase; below it the force is already saturated.</summary>
        private const double MINIMUM_GAIN = 0.001;

        /// <summary>
        /// Known hostile strikecraft the own force already clears this fast need no further strikecraft
        /// specialists; existing screens and pending units are part of the own force.
        /// </summary>
        private const float STRIKECRAFT_CLEAR_SECONDS = 30f;

        private readonly IShipClassMatchups _matchups;
        private readonly ForceComposition _candidateForce = new ForceComposition();

        public double SelectedScore { get; private set; }
        public bool StrikecraftCovered { get; private set; }

        public EnemyCounterProductionModel(IShipClassMatchups matchups)
        {
            _matchups = matchups;
        }

        /// <param name="isEmergency">
        /// The station is about to fall, or the fleet dies fast with no station pressure: only candidates that arrive
        /// within <paramref name="timeToLossSeconds"/> count, and the earlier arrival scores higher.
        /// </param>
        public bool TrySelect(
            ForceComposition own,
            ForceComposition hostile,
            IReadOnlyList<ProductionCandidate> candidates,
            out int selectedIndex,
            float availableCredits = 1f,
            int availableCapacity = int.MaxValue,
            bool isEmergency = false,
            float timeToLossSeconds = float.PositiveInfinity)
        {
            selectedIndex = -1;
            SelectedScore = 0.0;
            StrikecraftCovered = StrikecraftClearSeconds(own, hostile) <= STRIKECRAFT_CLEAR_SECONDS;
            if (hostile.IsEmpty && !isEmergency)
            {
                return false;
            }

            double baseline = hostile.IsEmpty ? 0.0 : Math.Log(CombatMatchup.Advantage(own, hostile));
            double bestScore = 0.0;
            for (int i = 0; i < candidates.Count; i++)
            {
                ProductionCandidate candidate = candidates[i];
                if (isEmergency && (float.IsPositiveInfinity(candidate.ArrivalSeconds) ||
                    !(candidate.ArrivalSeconds <= timeToLossSeconds)))
                {
                    continue;
                }

                double score = Score(own, hostile, candidate, baseline, availableCredits, availableCapacity, isEmergency);
                if (score > bestScore)
                {
                    bestScore = score;
                    SelectedScore = score;
                    selectedIndex = i;
                }
            }

            return selectedIndex >= 0;
        }

        /// <summary>
        /// The counter score of every candidate against the known hostile force (0: no gain, or a strikecraft
        /// specialist while hostile strikecraft are covered). The fleet plan weights its job deficits with it.
        /// </summary>
        public void ScoreAll(ForceComposition own, ForceComposition hostile,
            IReadOnlyList<ProductionCandidate> candidates, IList<double> scores, float availableCredits,
            int availableCapacity)
        {
            scores.Clear();
            StrikecraftCovered = StrikecraftClearSeconds(own, hostile) <= STRIKECRAFT_CLEAR_SECONDS;
            double baseline = hostile.IsEmpty ? 0.0 : Math.Log(CombatMatchup.Advantage(own, hostile));
            for (int i = 0; i < candidates.Count; i++)
            {
                scores.Add(hostile.IsEmpty ? 0.0
                    : Score(own, hostile, candidates[i], baseline, availableCredits, availableCapacity, false));
            }
        }

        private double Score(ForceComposition own, ForceComposition hostile, ProductionCandidate candidate,
            double baseline, float availableCredits, int availableCapacity, bool isEmergency)
        {
            if (StrikecraftCovered && candidate.Profile.IsStrikecraftSpecialist())
            {
                return 0.0;
            }

            _candidateForce.CopyFrom(own);
            _candidateForce.AddNew(candidate.Profile, candidate.IncludeHangar);
            double gain = hostile.IsEmpty
                ? candidate.Profile.GetCombatValue()
                : Math.Log(CombatMatchup.Advantage(_candidateForce, hostile)) - baseline;
            if (gain < MINIMUM_GAIN)
            {
                return 0.0;
            }

            // Price scarce credits and scarce fleet slots together. A rich, nearly full fleet
            // should replace losses with effective combat power per slot, not cheap hulls.
            double resourceCost = Math.Max(
                Math.Max(1, candidate.Price) / (double)Math.Max(1f, availableCredits),
                candidate.UnitCapacity / (double)Math.Max(1, availableCapacity));
            float preference = hostile.IsEmpty ? 1f : _matchups.GetPreference(candidate.Profile.ShipClass, hostile);
            return isEmergency
                ? gain * preference / (resourceCost * Math.Max(1f, candidate.ArrivalSeconds))
                : gain / resourceCost * preference / Math.Sqrt(1 + candidate.OwnedCount);
        }

        /// <summary>Seconds <paramref name="own"/> needs to destroy only the known hostile strikecraft.</summary>
        private static float StrikecraftClearSeconds(ForceComposition own, ForceComposition hostile)
        {
            float time = 0f;
            foreach (ShipClass target in ForceComposition.Classes)
            {
                if (!target.IsStrikecraft() || hostile.Hull(target) <= 0f)
                {
                    continue;
                }

                time += CombatMatchup.TimeToDestroyClass(hostile.Hull(target), hostile.Shields(target),
                    own.HullDps(target), own.ShieldDps(target), own.PiercingDps(target),
                    hostile.ShieldRegenPerUnit(target), hostile.HullRepairPerUnit(target));
            }
            return time;
        }
    }
}
