using System.Collections.Generic;

namespace EmpireAtWar.Battle.EnemyAi
{
    /// <summary>
    /// G2 (2026-11-30): picks the hostile station allied human ships siege. Orders and fire count at once; a fight with
    /// the defenders in front of the station counts once it lasted <see cref="SUSTAINED_FIGHT_SECONDS"/>. A latched
    /// siege holds until its station shows no evidence for <see cref="LEAVE_SECONDS"/> or is gone.
    /// </summary>
    public sealed class EnemyAllySiegeLatch
    {
        public const float SUSTAINED_FIGHT_SECONDS = 20f;
        public const float LEAVE_SECONDS = 30f;

        private readonly Dictionary<long, float> _fightSince = new Dictionary<long, float>();
        private readonly HashSet<long> _seen = new HashSet<long>();
        private readonly List<long> _stale = new List<long>();
        private long _candidateId;
        private float _candidateDistance = float.PositiveInfinity;
        private AllySiegeEvidence _candidateEvidence;
        private int _candidateHumanShips;
        private float _lastEvidenceAt;

        /// <summary>Latched station id; 0 without a siege.</summary>
        public long StationId { get; private set; }
        /// <summary>Evidence the latched station showed last.</summary>
        public AllySiegeEvidence Evidence { get; private set; }
        /// <summary>Allied human ships that gave that evidence.</summary>
        public int HumanShips { get; private set; }

        /// <summary>One hostile station this cycle; <paramref name="evidence"/> holds a fight as seen now.</summary>
        public void Observe(long stationId, AllySiegeEvidence evidence, int humanShips, float distance, float now)
        {
            _seen.Add(stationId);
            if ((evidence & AllySiegeEvidence.Fight) == 0)
            {
                _fightSince.Remove(stationId);
            }
            else
            {
                if (!_fightSince.TryGetValue(stationId, out float since))
                {
                    _fightSince[stationId] = since = now;
                }

                if (now - since < SUSTAINED_FIGHT_SECONDS)
                {
                    evidence &= ~AllySiegeEvidence.Fight;
                }
            }
            if (evidence == AllySiegeEvidence.None)
            {
                return;
            }

            if (stationId == StationId)
            {
                _lastEvidenceAt = now;
                Evidence = evidence;
                HumanShips = humanShips;
            }
            if (distance >= _candidateDistance)
            {
                return;
            }

            _candidateId = stationId;
            _candidateDistance = distance;
            _candidateEvidence = evidence;
            _candidateHumanShips = humanShips;
        }

        /// <summary>Ends the cycle: keeps the latched station, else takes the nearest station with evidence.</summary>
        public long Resolve(float now)
        {
            bool keep = StationId != 0 && _seen.Contains(StationId) && now - _lastEvidenceAt < LEAVE_SECONDS;
            if (!keep)
            {
                StationId = _candidateId;
                Evidence = _candidateEvidence;
                HumanShips = _candidateHumanShips;
                _lastEvidenceAt = now;
            }
            _stale.Clear();
            foreach (long id in _fightSince.Keys)
            {
                if (!_seen.Contains(id))
                {
                    _stale.Add(id);
                }
            }

            foreach (long id in _stale)
            {
                _fightSince.Remove(id);
            }

            _seen.Clear();
            _candidateId = 0;
            _candidateDistance = float.PositiveInfinity;
            _candidateEvidence = AllySiegeEvidence.None;
            _candidateHumanShips = 0;
            return StationId;
        }
    }
}
