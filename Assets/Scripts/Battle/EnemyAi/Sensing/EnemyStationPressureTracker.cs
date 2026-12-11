using System;
using System.Collections.Generic;

namespace EmpireAtWar.Battle.EnemyAi
{
    /// <summary>Own-station damage and visible contact memory shared by every group of one player.</summary>
    public sealed class EnemyStationPressureTracker
    {
        private const float DAMAGE_LATCH_FRACTION = 0.005f;
        private const float DAMAGE_WINDOW_SECONDS = 5f;
        private const float SUSTAINED_DAMAGE_SECONDS = 3f;
        private const float QUIET_SECONDS = 30f;
        /// <summary>Critical time-to-loss while no affordable defender is known.</summary>
        private const float FALLBACK_CRITICAL_SECONDS = 120f;
        /// <summary>Critical when the station falls within this many defender arrival times (W36).</summary>
        private const float CRITICAL_ARRIVAL_FACTOR = 2f;
        /// <summary>
        /// Never critical with a longer time-to-loss (D6, user 2026-12-09): the arrival time includes the AI's own build
        /// queue, so in battle 20261208_162443 a station 103–376 s from loss read as critical.
        /// </summary>
        internal const float CRITICAL_MAX_SECONDS = 180f;
        /// <summary>
        /// J1 (battle 20261211_095512): the station's defense holds once <see cref="DefenseAdvantage"/> stays at or above
        /// this for <see cref="DEFENSE_HOLDS_SECONDS"/>. The whole fleet sat in DefendBase for ~20 min at a
        /// median defense advantage of 6.24 (≥ 2 in all 57 rows after 700 s) while the station bled to death. Also the
        /// advantage the home detachment keeps (<c>EnemyDefendBaseState.DetachmentShips</c>).
        /// </summary>
        public const float DEFENSE_HOLDS_ADVANTAGE = 2f;
        /// <summary>J1: a holding defense ends below this advantage; it then needs <see cref="DEFENSE_HOLDS_SECONDS"/> again.</summary>
        public const float DEFENSE_BREAKS_ADVANTAGE = 1.5f;
        /// <summary>J1: battle seconds <see cref="DEFENSE_HOLDS_ADVANTAGE"/> must hold without a break before the defense holds.</summary>
        public const float DEFENSE_HOLDS_SECONDS = 60f;
        /// <summary>J2: while the pressure lasts one <c>stationPressure</c> row at most this often (plus one per on and off).</summary>
        public const float PRESSURE_ROW_SECONDS = 30f;
        private const string CAUSE_VISIBLE_THREAT = "visibleThreat";
        private const string CAUSE_DAMAGE = "damage";
        private readonly Queue<(float Time, float Loss)> _losses = new Queue<(float, float)>();
        private long _stationId;
        private float _durability;
        private float _maximumDurability;
        private float _observedAt;
        private float _lastPressureAt;
        private float _windowLoss;
        private float _startedAt;
        // J1: battle time since DefenseAdvantage stayed at or above DEFENSE_HOLDS_ADVANTAGE; NaN while it did not.
        private float _defenseStrongSince = float.NaN;
        // J2: the pressure state of the last stationPressure row, and when the next row is due while it lasts.
        private bool _rowPressure;
        private float _nextRowAt;

        public long StationId => _stationId;
        /// <summary>
        /// J1: station pressure is on, the station is not critical, and <see cref="DefenseAdvantage"/> stayed at or above
        /// <see cref="DEFENSE_HOLDS_ADVANTAGE"/> for <see cref="DEFENSE_HOLDS_SECONDS"/>. It ends when the station turns
        /// critical, the advantage drops below <see cref="DEFENSE_BREAKS_ADVANTAGE"/> or the pressure ends. Updated by
        /// <see cref="NoteDefense"/>.
        /// </summary>
        public bool DefenseHolds { get; private set; }
        /// <summary>J1: ships the planner keeps home as the station's detachment while the defense holds; 0 otherwise.</summary>
        public int HomeGuardShips { get; private set; }
        /// <summary>J1: main-force ships released from the station defense while the defense holds; 0 otherwise.</summary>
        public int ReleasedShips { get; private set; }
        /// <summary>J2: what set the pressure last: <c>visibleThreat</c> or <c>damage</c>; <c>none</c> before any.</summary>
        public string PressureCause { get; private set; } = "none";

        /// <summary>
        /// J2: the <c>stationPressure</c> row fields this tracker owns (the attackers come from the base threat builder):
        /// cause, threat position, defense advantage, time-to-loss, critical, defense holds, home guard and released ships.
        /// </summary>
        internal string PressureRowFields => FormattableString.Invariant(
            $"cause={PressureCause};threat={(HasThreatPosition ? FormattableString.Invariant($"({ThreatX:F0} {ThreatZ:F0})") : "none")};defenseAdvantage={DefenseAdvantage:F2};timeToLoss={EstimatedTimeToLossSeconds:F1};critical={IsStationCritical};defenseHolds={DefenseHolds};homeGuard={HomeGuardShips};released={ReleasedShips}");
        public bool HasPressure { get; private set; }
        public float DurabilityFraction => _maximumDurability > 0f ? _durability / _maximumDurability : 1f;
        public float EstimatedTimeToLossSeconds { get; private set; } = float.PositiveInfinity;
        /// <summary>
        /// Arrival time (queue + build + travel) of the quickest affordable defender; infinity when none is known.
        /// Set by production each evaluation.
        /// </summary>
        public float DefenderArrivalSeconds { get; set; } = float.PositiveInfinity;
        /// <summary>
        /// Rating of the defenders at the pressured station (ships, platforms, the station's guns and capped durability)
        /// against its known attackers; infinity without pressure. Set by the context builder each assessment.
        /// </summary>
        public float DefenseAdvantage { get; set; } = float.PositiveInfinity;
        /// <summary>
        /// The station is about to fall: its time-to-loss is below twice the arrival time of the quickest affordable
        /// defender, at most <see cref="CRITICAL_MAX_SECONDS"/> (<see cref="FALLBACK_CRITICAL_SECONDS"/> while none is
        /// known). No durability share: stripped shields stay near 0 for a whole siege and made a slow siege read as
        /// critical for 19 min (W36).
        /// </summary>
        public bool IsStationCritical => HasPressure && EstimatedTimeToLossSeconds < CriticalTimeToLossSeconds;
        public float CriticalTimeToLossSeconds => float.IsPositiveInfinity(DefenderArrivalSeconds)
            ? FALLBACK_CRITICAL_SECONDS
            : Math.Min(CRITICAL_ARRIVAL_FACTOR * DefenderArrivalSeconds, CRITICAL_MAX_SECONDS);
        /// <summary>Why the station is critical, for telemetry: <c>arrival</c>, <c>fallback</c> or <c>none</c>.</summary>
        public string CriticalCause => !IsStationCritical ? "none" :
            float.IsPositiveInfinity(DefenderArrivalSeconds) ? "fallback" : "arrival";
        /// <summary>
        /// Telemetry fields beside the critical flag: defender arrival, the critical window it gives
        /// (<see cref="CriticalTimeToLossSeconds"/>) and <see cref="DefenseAdvantage"/>. Rows add time-to-loss themselves.
        /// </summary>
        internal string CriticalFields => FormattableString.Invariant(
            $"defenderArrival={DefenderArrivalSeconds:F1};criticalWindow={CriticalTimeToLossSeconds:F1};defenseAdvantage={DefenseAdvantage:F2}");
        public float LastDamageTime { get; private set; } = float.NegativeInfinity;
        public bool HasThreatPosition { get; private set; }
        public float ThreatX { get; private set; }
        public float ThreatY { get; private set; }
        public float ThreatZ { get; private set; }

        internal bool WasDamagedRecently(long stationId, float now, float duration) =>
            _stationId == stationId && now - LastDamageTime <= duration;

        public void ObserveThreatPosition(float x, float y, float z)
        {
            HasThreatPosition = true;
            ThreatX = x;
            ThreatY = y;
            ThreatZ = z;
        }

        public void Update(long stationId, float durability, float maximumDurability, float time, long visibleThreatId = 0)
        {
            if (_stationId != stationId)
            {
                Reset();
                _stationId = stationId;
                _durability = durability;
                _startedAt = time;
                _observedAt = time;
            }
            _maximumDurability = maximumDurability;
            float loss = Math.Max(0f, _durability - durability);
            _durability = durability;
            if (loss > 0f)
            {
                _losses.Enqueue((time, loss));
                _windowLoss += loss;
                LastDamageTime = time;
            }
            while (_losses.Count > 0 && time - _losses.Peek().Time > DAMAGE_WINDOW_SECONDS)
            {
                _windowLoss -= _losses.Dequeue().Loss;
            }

            bool sustainedDamage = loss > 0f && _losses.Count >= 2 &&
                time - _losses.Peek().Time >= SUSTAINED_DAMAGE_SECONDS &&
                _windowLoss >= _maximumDurability * DAMAGE_LATCH_FRACTION;
            if (visibleThreatId != 0 || sustainedDamage)
            {
                HasPressure = true;
                _lastPressureAt = time;
                PressureCause = visibleThreatId != 0 ? CAUSE_VISIBLE_THREAT : CAUSE_DAMAGE;
            }
            if (time - _lastPressureAt >= QUIET_SECONDS)
            {
                HasPressure = false;
                HasThreatPosition = false;
            }
            if (time > _observedAt)
            {
                float duration = Math.Min(DAMAGE_WINDOW_SECONDS, time - _startedAt);
                EstimatedTimeToLossSeconds = _windowLoss > 0f && duration > 0f
                    ? durability * duration / _windowLoss : float.PositiveInfinity;
                _observedAt = time;
            }
        }

        /// <summary>
        /// J1: updates <see cref="DefenseHolds"/> after <see cref="DefenseAdvantage"/> was set for this cycle;
        /// <paramref name="now"/> is battle time.
        /// </summary>
        public void NoteDefense(float now)
        {
            if (!HasPressure || IsStationCritical)
            {
                DefenseHolds = false;
                _defenseStrongSince = float.NaN;
                return;
            }
            if (DefenseHolds)
            {
                if (DefenseAdvantage < DEFENSE_BREAKS_ADVANTAGE)
                {
                    DefenseHolds = false;
                    _defenseStrongSince = float.NaN;
                }
                return;
            }
            if (!(DefenseAdvantage >= DEFENSE_HOLDS_ADVANTAGE))
            {
                _defenseStrongSince = float.NaN;
                return;
            }
            if (float.IsNaN(_defenseStrongSince))
            {
                _defenseStrongSince = now;
            }

            DefenseHolds = now - _defenseStrongSince >= DEFENSE_HOLDS_SECONDS;
        }

        /// <summary>J1: the home detachment and the released ships the planner set this cycle (telemetry).</summary>
        public void NoteHomeGuard(int homeGuardShips, int releasedShips)
        {
            HomeGuardShips = homeGuardShips;
            ReleasedShips = releasedShips;
        }

/// <summary>
        /// J2: true when a <c>stationPressure</c> row is due at battle time <paramref name="now"/>: on every change of
        /// <see cref="HasPressure"/> (on and off), and at most every <see cref="PRESSURE_ROW_SECONDS"/> while it lasts.
        /// </summary>
        public bool TryTakePressureRow(float now)
        {
            if (HasPressure != _rowPressure)
            {
                _rowPressure = HasPressure;
                _nextRowAt = now + PRESSURE_ROW_SECONDS;
                return true;
            }
            if (!HasPressure || now < _nextRowAt)
            {
                return false;
            }

            _nextRowAt = now + PRESSURE_ROW_SECONDS;
            return true;
        }

        public void Reset()
        {
            DefenseHolds = false;
            _defenseStrongSince = float.NaN;
            HomeGuardShips = 0;
            ReleasedShips = 0;
            _stationId = 0;
            _durability = 0f;
            _maximumDurability = 0f;
            _windowLoss = 0f;
            _lastPressureAt = float.NegativeInfinity;
            _losses.Clear();
            HasPressure = false;
            HasThreatPosition = false;
            LastDamageTime = float.NegativeInfinity;
            EstimatedTimeToLossSeconds = float.PositiveInfinity;
            DefenseAdvantage = float.PositiveInfinity;
        }
    }
}
