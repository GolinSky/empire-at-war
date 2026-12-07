using System;
using System.Collections.Generic;
using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Battle.Entities.Squadrons;
using UnityEngine;

namespace EmpireAtWar.Battle.EnemyAi
{
    /// <summary>
    /// Spreads wings over capture targets. A target with known defenders (hostile units and armed structures in
    /// range) gets wings only when together they are at least an even match; otherwise every wing stays away.
    /// Wing groups choose inside their own zone first (<see cref="AssignInZone"/>): they land on mining spots, where
    /// the mine and the satellite pads in reach flip together. The rest are spread after.
    /// </summary>
    public sealed class EnemySquadronCaptureAssignments
    {
        /// <summary>Wing power over the defenders needed to go in: an even fight.</summary>
        private const float EVEN_FIGHT = 1f;
        /// <summary>A group this large splits in half over the two best mining spots of its zone.</summary>
        public const int SPLIT_GROUP_WINGS = 6;
        /// <summary>A spreading group (group A) sends at least this many wings to each mining spot it works.</summary>
        public const int MIN_SPOT_WINGS = 2;

        private readonly Dictionary<Vector3, int> _targets = new Dictionary<Vector3, int>();
        private readonly Dictionary<Vector3, ForceComposition> _defenders = new Dictionary<Vector3, ForceComposition>();
        private readonly List<ForceComposition> _defenderCache = new List<ForceComposition>();
        private readonly HashSet<Vector3> _threatened = new HashSet<Vector3>();
        private readonly HashSet<Vector3> _satellitePads = new HashSet<Vector3>();
        private readonly HashSet<Vector3> _mines = new HashSet<Vector3>();
        // Capture radius per satellite pad: a wing standing within it of the pad captures the pad.
        private readonly Dictionary<Vector3, float> _padRadius = new Dictionary<Vector3, float>();
        // Every mining spot with its capture radius, whoever owns the mine: pads around it are taken from there.
        private readonly Dictionary<Vector3, float> _spots = new Dictionary<Vector3, float>();
        private readonly List<Vector3> _zoneSpots = new List<Vector3>();
        private readonly List<Vector3> _zoneSites = new List<Vector3>();
        private readonly List<ISquadronFacade> _part = new List<ISquadronFacade>();
        private readonly HashSet<Vector3> _takenSpots = new HashSet<Vector3>();
        // Wings sent to an uncontested mining spot: they hold inside its circle (a move, not an attack-move).
        private readonly Dictionary<ISquadronFacade, float> _holds = new Dictionary<ISquadronFacade, float>();
        private Vector3 _zoneHome;
        private readonly Comparison<Vector3> _compareByHome;
        // Free sites beside an allied base: income is shared, so they are taken only after other free sites.
        private readonly HashSet<Vector3> _lowPriority = new HashSet<Vector3>();
        private readonly List<Vector3> _contestedTargets = new List<Vector3>();
        private readonly List<Vector3> _openingTargets = new List<Vector3>();
        private readonly Dictionary<ISquadronFacade, Vector3> _assignments = new Dictionary<ISquadronFacade, Vector3>();
        private readonly Dictionary<ISquadronFacade, Vector3> _previous = new Dictionary<ISquadronFacade, Vector3>();
        private readonly List<ISquadronFacade> _picked = new List<ISquadronFacade>();
        private readonly ForceComposition _wingForce = new ForceComposition();

        public bool HasTargets => _targets.Count > 0;

        public EnemySquadronCaptureAssignments() => _compareByHome = CompareByHome;

        /// <summary>
        /// The wing goes to an uncontested mining spot: once inside <paramref name="radius"/> of it, it holds there
        /// with a move order until the mine and the pads around flip.
        /// </summary>
        public bool TryGetHold(ISquadronFacade squadron, out float radius) => _holds.TryGetValue(squadron, out radius);

        /// <summary>One wing per opening target, as far as the wings reach.</summary>
        public int GetOpeningWingBudget(int availableWings) => Mathf.Min(_openingTargets.Count, availableWings);

        public void ClearTargets()
        {
            _targets.Clear();
            _defenders.Clear();
            _threatened.Clear();
            _satellitePads.Clear();
            _mines.Clear();
            _padRadius.Clear();
            _spots.Clear();
            _lowPriority.Clear();
            _openingTargets.Clear();
        }

        /// <param name="captureRadius">Capture circle of a satellite pad; a wing inside it captures the pad.</param>
        /// <remarks>
        /// A pad inside the capture circle of a pad already added is taken by the same wing, so it is no target of its
        /// own: overlapping pads (home ring, relay rings) count once, and more pads never ask for more wings.
        /// </remarks>
        public void AddTarget(Vector3 target, bool threatened = false, bool isSatellitePad = false, bool isMine = false,
            float captureRadius = 0f)
        {
            if (isSatellitePad && TryFindCoveringPad(target, captureRadius, out Vector3 covering))
            {
                if (threatened)
                {
                    _threatened.Add(covering);
                }

                return;
            }
            _targets[target] = 0;
            if (threatened)
            {
                _threatened.Add(target);
            }

            if (isSatellitePad)
            {
                _satellitePads.Add(target);
                _padRadius[target] = captureRadius;
            }
            if (isMine)
            {
                _mines.Add(target);
            }
        }

        private bool TryFindCoveringPad(Vector3 pad, float captureRadius, out Vector3 covering)
        {
            foreach (Vector3 added in _satellitePads)
            {
                float radius = Mathf.Min(captureRadius, _padRadius[added]);
                if (EnemyZoneGeometry.PlanarDistanceSquared(added, pad) > radius * radius)
                {
                    continue;
                }

                covering = added;
                return true;
            }
            covering = default;
            return false;
        }

        /// <summary>A mining site, captured or not: wings landing inside <paramref name="radius"/> take it and the pads in reach.</summary>
        public void AddMiningSpot(Vector3 spot, float radius) => _spots[spot] = radius;

        /// <summary>The zone holds at least one target, free or contested.</summary>
        public bool HasTargetIn(Vector3 center, float reach)
        {
            foreach (Vector3 target in _targets.Keys)
            {
                if (EnemyZoneGeometry.PlanarDistanceSquared(target, center) <= reach * reach)
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// The uncontested mine still to take nearest <paramref name="home"/>, within <paramref name="reach"/> of it.
        /// Call after <see cref="RateTargets"/>.
        /// </summary>
        public bool TryGetFreeMineNear(Vector3 home, float reach, out Vector3 mine)
        {
            mine = default;
            bool found = false;
            float best = reach * reach;
            foreach (Vector3 target in _mines)
            {
                if (IsContested(target))
                {
                    continue;
                }

                float distance = EnemyZoneGeometry.PlanarDistanceSquared(target, home);
                if (distance > best)
                {
                    continue;
                }

                mine = target;
                best = distance;
                found = true;
            }

            return found;
        }

        /// <summary>
        /// Asks <paramref name="fillDefenders"/> for the hostile force at every target added so far. A target left
        /// empty is uncontested and needs one wing.
        /// </summary>
        public void RateTargets(Action<Vector3, ForceComposition> fillDefenders)
        {
            _defenders.Clear();
            foreach (Vector3 target in _targets.Keys)
            {
                Rate(target, fillDefenders);
            }

            foreach (Vector3 spot in _spots.Keys)
            {
                if (!_defenders.ContainsKey(spot))
                {
                    Rate(spot, fillDefenders);
                }
            }
        }

        private void Rate(Vector3 point, Action<Vector3, ForceComposition> fillDefenders)
        {
            if (_defenderCache.Count == _defenders.Count)
            {
                _defenderCache.Add(new ForceComposition());
            }

            ForceComposition defenders = _defenderCache[_defenders.Count];
            defenders.Clear();
            fillDefenders(point, defenders);
            _defenders.Add(point, defenders);
        }

        /// <summary>Marks unthreatened non-pad targets within <paramref name="radius"/> of an allied base as last choices.</summary>
        public void DeprioritizeNear(Vector3 position, float radius)
        {
            foreach (Vector3 target in _targets.Keys)
            {
                if (!_threatened.Contains(target) && !_satellitePads.Contains(target) &&
                    (target - position).sqrMagnitude <= radius * radius)
                {
                    _lowPriority.Add(target);
                }
            }
        }

        public void PrioritizeArea(Vector3 center, float radius)
        {
            Vector3 bestPoint = default;
            float bestDistance = float.PositiveInfinity;
            bool bestIsPad = false;
            foreach (Vector3 target in _targets.Keys)
            {
                float distance = (target - center).sqrMagnitude;
                if (distance > radius * radius || _openingTargets.Contains(target))
                {
                    continue;
                }

                if (distance < 0.01f)
                {
                    _openingTargets.Add(target);
                    return;
                }
                bool isPad = _satellitePads.Contains(target);
                if (bestIsPad && !isPad || bestIsPad == isPad && distance >= bestDistance)
                {
                    continue;
                }

                bestPoint = target;
                bestDistance = distance;
                bestIsPad = isPad;
            }
            if (!float.IsPositiveInfinity(bestDistance))
            {
                _openingTargets.Add(bestPoint);
            }
        }

        /// <param name="addWing">Adds a wing at its current strength to a force; needed once a target is contested.</param>
        public void Assign(IReadOnlyList<ISquadronFacade> squadrons, Action<ISquadronFacade, ForceComposition> addWing = null)
        {
            BeginAssignment();
            AssignRemaining(squadrons, addWing);
        }

        /// <summary>Starts a new pass: the last assignments are remembered so wings keep their target.</summary>
        public void BeginAssignment()
        {
            _previous.Clear();
            foreach (KeyValuePair<ISquadronFacade, Vector3> pair in _assignments)
            {
                _previous.Add(pair.Key, pair.Value);
            }

            _assignments.Clear();
            _holds.Clear();
        }

        /// <summary>
        /// Assigns one wing group inside its zone. The group lands on a mining spot that still has something to take
        /// (its mine or a satellite pad in reach), nearest the group's wings first; a group of <see cref="SPLIT_GROUP_WINGS"/> or more
        /// splits in half over the two best spots. An uncontested spot is held from inside its circle; a contested
        /// one is fought for when the wings at least match its defenders, else the next spot is tried. With no spot
        /// left the wings take the remaining site nearest home (free first, else they fight for it) and, with nothing
        /// left at all, hold the zone center. A group is never left idle.
        /// A spreading group (group A) splits into parts of at least <see cref="MIN_SPOT_WINGS"/> wings, one per
        /// mining spot with work; a part that wins no spot joins the next part. It never parks on a contested site it
        /// cannot win: with no free site left it holds the zone center.
        /// </summary>
        /// <param name="addWing">Adds a wing at its current strength to a force, to rate a contested spot.</param>
        public void AssignInZone(IReadOnlyList<ISquadronFacade> wings, Vector3 center, float reach, Vector3 home,
            Action<ISquadronFacade, ForceComposition> addWing, bool spread = false)
        {
            if (wings.Count == 0)
            {
                return;
            }
            // Zone macro (user 2026-12-07): wings arriving in a zone take the mining spots nearest them first.
            Vector3 arrival = Vector3.zero;
            foreach (ISquadronFacade wing in wings)
            {
                arrival += wing.WorldPosition;
            }

            _zoneHome = arrival / wings.Count;
            _zoneSpots.Clear();
            foreach (Vector3 spot in _spots.Keys)
            {
                if (EnemyZoneGeometry.PlanarDistanceSquared(spot, center) <= reach * reach && HasWorkAt(spot))
                {
                    _zoneSpots.Add(spot);
                }
            }

            _zoneSpots.Sort(_compareByHome);
            _zoneHome = home;
            _zoneSites.Clear();
            foreach (Vector3 target in _targets.Keys)
            {
                if (EnemyZoneGeometry.PlanarDistanceSquared(target, center) <= reach * reach)
                {
                    _zoneSites.Add(target);
                }
            }

            _zoneSites.Sort(_compareByHome);

            int parts = spread
                ? Mathf.Max(1, Mathf.Min(wings.Count / MIN_SPOT_WINGS, _zoneSpots.Count))
                : wings.Count >= SPLIT_GROUP_WINGS && _zoneSpots.Count >= 2 ? 2 : 1;
            _takenSpots.Clear();
            for (int part = 0; part < parts; part++)
            {
                bool last = part == parts - 1;
                // Unassigned wings of an earlier part that won nothing are gathered again here.
                int to = (part + 1) * wings.Count / parts;
                Vector3? spot = AssignPart(wings, 0, to, center, addWing, fallback: last, parkOnContested: !spread);
                if (spot.HasValue)
                {
                    _takenSpots.Add(spot.Value);
                }
            }
        }

        /// <returns>The mining spot the part took, or null when it went elsewhere or (without fallback) nowhere.</returns>
        private Vector3? AssignPart(IReadOnlyList<ISquadronFacade> wings, int from, int to, Vector3 center,
            Action<ISquadronFacade, ForceComposition> addWing, bool fallback, bool parkOnContested)
        {
            _part.Clear();
            for (int i = from; i < to; i++)
            {
                if (!_assignments.ContainsKey(wings[i]))
                {
                    _part.Add(wings[i]);
                }
            }

            if (_part.Count == 0)
            {
                return null;
            }

            foreach (Vector3 spot in _zoneSpots)
            {
                if (_takenSpots.Contains(spot))
                {
                    continue;
                }

                bool contested = IsContested(spot);
                if (contested && !Wins(spot, addWing))
                {
                    continue;
                }

                AssignPartTo(spot, contested ? (float?)null : _spots[spot]);
                return spot;
            }
            if (!fallback)
            {
                return null;
            }

            // No mining spot is left or winnable: the remaining site nearest home, free first, else fight for it.
            foreach (Vector3 site in _zoneSites)
            {
                if (IsContested(site))
                {
                    continue;
                }

                AssignPartTo(site, null);
                return null;
            }
            AssignPartTo(parkOnContested && _zoneSites.Count > 0 ? _zoneSites[0] : center, null);
            return null;
        }

        private void AssignPartTo(Vector3 target, float? holdRadius)
        {
            foreach (ISquadronFacade wing in _part)
            {
                _assignments.Add(wing, target);
                if (_targets.ContainsKey(target))
                {
                    _targets[target]++;
                }

                if (holdRadius.HasValue)
                {
                    _holds.Add(wing, holdRadius.Value);
                }
            }
        }

        private bool Wins(Vector3 spot, Action<ISquadronFacade, ForceComposition> addWing)
        {
            _wingForce.Clear();
            foreach (ISquadronFacade wing in _part)
            {
                addWing(wing, _wingForce);
            }

            return CombatMatchup.Advantage(_wingForce, _defenders[spot]) >= EVEN_FIGHT;
        }

        /// <summary>The spot's mine or a satellite pad whose circle covers the spot can still be taken.</summary>
        private bool HasWorkAt(Vector3 spot)
        {
            if (_targets.ContainsKey(spot))
            {
                return true;
            }

            foreach (Vector3 pad in _satellitePads)
            {
                float radius = _padRadius[pad];
                if (EnemyZoneGeometry.PlanarDistanceSquared(pad, spot) <= radius * radius)
                {
                    return true;
                }
            }
            return false;
        }

        // Base-side (nearer home) first.
        private int CompareByHome(Vector3 left, Vector3 right) =>
            EnemyZoneGeometry.PlanarDistanceSquared(left, _zoneHome).CompareTo(EnemyZoneGeometry.PlanarDistanceSquared(right, _zoneHome));

        /// <summary>Spreads every wing not yet assigned in this pass, as <see cref="Assign"/> does.</summary>
        public void AssignRemaining(IReadOnlyList<ISquadronFacade> squadrons, Action<ISquadronFacade, ForceComposition> addWing = null)
        {

            foreach (Vector3 target in _threatened)
            {
                AssignForce(squadrons, target, addWing);
            }
            // Opening: one wing per free zone before any zone gets a second, then contested zones a winning force.
            foreach (Vector3 target in _openingTargets)
            {
                if (!IsContested(target))
                {
                    AssignForce(squadrons, target, addWing);
                }
            }

            foreach (Vector3 target in _openingTargets)
            {
                AssignForce(squadrons, target, addWing);
            }

            // Fill uncovered sites before adding extra wings to any of them.
            foreach (ISquadronFacade squadron in squadrons)
            {
                if (!_assignments.ContainsKey(squadron) &&
                    _previous.TryGetValue(squadron, out Vector3 target) && _targets.ContainsKey(target))
                {
                    AssignForce(squadrons, target, addWing);
                }
            }

            _contestedTargets.Clear();
            foreach (Vector3 target in _targets.Keys)
            {
                if (IsContested(target))
                {
                    _contestedTargets.Add(target);
                }
            }

            foreach (Vector3 target in _contestedTargets)
            {
                AssignForce(squadrons, target, addWing);
            }

            foreach (ISquadronFacade squadron in squadrons)
            {
                if (_assignments.ContainsKey(squadron))
                {
                    continue;
                }

                bool found = false;
                Vector3 best = default;
                int fewest = int.MaxValue;
                float closest = float.MaxValue;
                foreach (KeyValuePair<Vector3, int> candidate in _targets)
                {
                    // A contested target without a winning force stays empty: a lone extra wing would only die there.
                    if (candidate.Value == 0 && IsContested(candidate.Key))
                    {
                        continue;
                    }

                    float distance = (candidate.Key - squadron.WorldPosition).sqrMagnitude;
                    bool threatened = _threatened.Contains(candidate.Key);
                    bool bestThreatened = _threatened.Contains(best);
                    bool low = _lowPriority.Contains(candidate.Key);
                    bool bestLow = found && _lowPriority.Contains(best);
                    if (!found || candidate.Value < fewest || candidate.Value == fewest &&
                        (bestLow && !low || bestLow == low &&
                         (threatened && !bestThreatened || threatened == bestThreatened && distance < closest)))
                    {
                        found = true;
                        best = candidate.Key;
                        fewest = candidate.Value;
                        closest = distance;
                    }
                }
                if (!found)
                {
                    continue;
                }

                _assignments.Add(squadron, best);
                _targets[best]++;
            }
        }

        private bool IsContested(Vector3 target) =>
            _defenders.TryGetValue(target, out ForceComposition defenders) && !defenders.IsEmpty;

        /// <summary>
        /// Gives an uncovered target its force: one wing when uncontested, otherwise the closest free wings until
        /// they match the defenders. Assigns nothing when the free wings together are not enough.
        /// </summary>
        private void AssignForce(IReadOnlyList<ISquadronFacade> squadrons, Vector3 target,
            Action<ISquadronFacade, ForceComposition> addWing)
        {
            if (_targets[target] != 0)
            {
                return;
            }

            bool contested = IsContested(target);
            _picked.Clear();
            _wingForce.Clear();
            while (true)
            {
                ISquadronFacade closest = FindClosestFree(squadrons, target);
                if (closest == null)
                {
                    return;
                }

                _picked.Add(closest);
                if (!contested)
                {
                    break;
                }

                addWing(closest, _wingForce);
                if (CombatMatchup.Advantage(_wingForce, _defenders[target]) >= EVEN_FIGHT)
                {
                    break;
                }
            }
            foreach (ISquadronFacade squadron in _picked)
            {
                _assignments.Add(squadron, target);
                _targets[target]++;
            }
        }

        private ISquadronFacade FindClosestFree(IReadOnlyList<ISquadronFacade> squadrons, Vector3 target)
        {
            ISquadronFacade closest = null;
            float closestDistance = float.MaxValue;
            foreach (ISquadronFacade squadron in squadrons)
            {
                if (_assignments.ContainsKey(squadron) || _picked.Contains(squadron))
                {
                    continue;
                }

                float distance = (target - squadron.WorldPosition).sqrMagnitude;
                if (_previous.TryGetValue(squadron, out Vector3 previous) && previous == target)
                {
                    distance = -1f;
                }

                if (distance >= closestDistance)
                {
                    continue;
                }

                closest = squadron;
                closestDistance = distance;
            }
            return closest;
        }

        /// <summary>
        /// Every target as position, assigned wings and its contested / opening / threatened / pad / mine flags, then
        /// the mining spots wings landed on, for telemetry.
        /// </summary>
        public string Describe()
        {
            var text = new System.Text.StringBuilder();
            foreach (KeyValuePair<Vector3, int> target in _targets)
            {
                text.Append(FormattableString.Invariant(
                    $"({target.Key.x:F0} {target.Key.z:F0}):got{target.Value}{(IsContested(target.Key) ? $":defenders{_defenders[target.Key].UnitCount}" : "")}{(_openingTargets.Contains(target.Key) ? ":opening" : "")}{(_threatened.Contains(target.Key) ? ":threatened" : "")}{(_satellitePads.Contains(target.Key) ? ":pad" : "")}{(_mines.Contains(target.Key) ? ":mine" : "")} "));
            }

            text.Append("spots=");
            foreach (Vector3 spot in _spots.Keys)
            {
                int landed = 0;
                foreach (Vector3 assigned in _assignments.Values)
                {
                    if (assigned == spot)
                    {
                        landed++;
                    }
                }

                if (landed > 0)
                {
                    text.Append(FormattableString.Invariant($"({spot.x:F0} {spot.z:F0}):wings{landed} "));
                }
            }
            return text.ToString();
        }

        public bool TryGetTarget(ISquadronFacade squadron, out Vector3 target) =>
            _assignments.TryGetValue(squadron, out target);

        public void Release(ISquadronFacade squadron)
        {
            _assignments.Remove(squadron);
            _holds.Remove(squadron);
            _previous.Remove(squadron);
        }
    }
}
