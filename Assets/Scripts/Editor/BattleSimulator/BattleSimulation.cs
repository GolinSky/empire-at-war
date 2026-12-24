using System;
using System.Collections.Generic;
using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Battle.Entities;
using EmpireAtWar.Battle.Health;

namespace EmpireAtWar.Editor.BattleSimulator
{
    public sealed class BattleSimulation
    {
        public const double STEP_SECONDS = 0.05;
        private readonly BattleSetup _setup;
        private readonly Random _random;
        private readonly WeaponModel _weapons;
        private readonly DamageMatrixData _matrix;
        private readonly bool _detailed;
        private readonly List<SimUnit> _units = new List<SimUnit>();
        private readonly List<SimUnit> _candidates = new List<SimUnit>();
        private readonly List<int> _points = new List<int>();
        private readonly SortedDictionary<int, List<SimImpact>> _impacts = new SortedDictionary<int, List<SimImpact>>();
        private readonly Stack<List<SimImpact>> _impactBuffers = new Stack<List<SimImpact>>();
        private readonly ITargetPolicy[] _policies;
        private int _tick;
        public BattleResult Result { get; }
        public bool IsComplete { get; private set; }

        public BattleSimulation(BattleSetup setup, IReadOnlyDictionary<string, SimUnitDefinition> definitions,
            DamageMatrixData matrix, int seed, bool detailed = true)
        {
            _setup = setup;
            _random = new Random(seed);
            _weapons = new WeaponModel(matrix.GetAccuracyTable());
            _matrix = matrix;
            _detailed = detailed;
            Result = new BattleResult { Seed = seed };
            _policies = new[] { Policy(setup.PolicyA), Policy(setup.PolicyB) };
            if (!float.IsFinite(setup.TimeLimit) || setup.TimeLimit <= 0 || !float.IsFinite(setup.Distance) || setup.Distance < -1)
                throw new InvalidOperationException("Time limit must be positive; distance must be -1 (unit range) or nonnegative.");
            AddSide(setup.SideA, 0, definitions, matrix);
            AddSide(setup.SideB, 1, definitions, matrix);
            Sample(0);
        }

        private void AddSide(List<BattleFleetEntry> entries, int side, IReadOnlyDictionary<string, SimUnitDefinition> definitions, DamageMatrixData matrix)
        {
            if (entries.Count == 0) throw new InvalidOperationException("Both sides need at least one unit.");
            float rowEnd = 0;
            foreach (BattleFleetEntry entry in entries)
            {
                if (entry.Quantity < 1 || entry.Quantity > 100 || !float.IsFinite(entry.ArcFactor) || entry.ArcFactor < 0 || entry.ArcFactor > 1)
                    throw new InvalidOperationException("Quantity must be 1–100 and arc factor 0–1.");
                for (int i = 0; i < entry.Quantity; i++)
                {
                    var unit = new SimUnit(definitions[entry.UnitId], entry, side, _units.Count, matrix, _random, _setup.AlphaStrike);
                    unit.RowPosition = rowEnd + unit.Definition.NavigationRadius;
                    rowEnd += 2 * unit.Definition.NavigationRadius;
                    _units.Add(unit);
                    Result.Units.Add(unit.Stats);
                }
            }
        }

        public void Step()
        {
            if (IsComplete) return;
            double time = _tick * STEP_SECONDS;
            foreach (SimUnit unit in _units)
            {
                if (unit.IsDestroyed || unit.Modifiers.IsIonDisabled) continue;
                int bearing = 0;
                foreach (SimMount mount in unit.Mounts)
                {
                    if (mount.HardPoint.IsDestroyed) continue;
                    // Out-of-arc mounts keep their cycle without firing, so they take over a destroyed mount's place in step.
                    bool fires = bearing++ < unit.Bearing;
                    while (mount.NextShot <= time + 0.000001)
                    {
                        if (fires && mount.Shot == 0 && !mount.CanStartSalvo(mount.NextShot))
                        {
                            mount.SalvoStart = time + STEP_SECONDS;
                            break;
                        }
                        if (fires) Fire(unit, mount, time);
                        else mount.HasQueuedTarget = false;
                        mount.Advance();
                    }
                }
            }
            if (_impacts.TryGetValue(_tick, out List<SimImpact> impacts))
            {
                foreach (SimImpact impact in impacts)
                    if (BattleDamageResolver.Apply(impact, time, Result, _detailed)) Detonate(impact, time);
                _impacts.Remove(_tick);
                impacts.Clear();
                _impactBuffers.Push(impacts);
            }
            bool aliveA = false, aliveB = false;
            foreach (SimUnit unit in _units)
            {
                unit.Regenerate(time, _tick == 0 ? 0 : (float)STEP_SECONDS);
                unit.UpdateStats();
                if (!unit.IsDestroyed) { if (unit.Stats.Side == 0) aliveA = true; else aliveB = true; }
            }
            Result.Duration = time;
            IsComplete = !aliveA || !aliveB || time + STEP_SECONDS > _setup.TimeLimit + 0.000001;
            if (IsComplete)
            {
                Result.Winner = aliveA == aliveB ? -1 : aliveA ? 0 : 1;
                Result.Reason = !aliveA && !aliveB ? "Mutual destruction" : aliveA && aliveB ? "Timeout" : "Elimination";
            }
            if (_tick % 10 == 0 || IsComplete) Sample(time);
            _tick++;
        }

        private void Fire(SimUnit source, SimMount mount, double time)
        {
            WeaponProfile profile = mount.Definition.Profile;
            if (mount.Shot == 0)
            {
                if (!SelectTarget(source, mount)) return;
                mount.StartReload();
                mount.QueueFollower();
                if (mount.Definition.OncePerAttackRun)
                    mount.AttackRunSeconds = source.Definition.AttackRuns.GetSeconds(mount.Target.Definition.TargetRadius);
            }
            SimUnit selected = mount.Target;
            if (selected == null || selected.IsDestroyed) return;
            int point = mount.TargetHardPointId;
            // Active salvos retain ship aim points destroyed after the first shot, like CanStillHit.
            if (selected.Definition.ShipClass.IsStrikecraft() && selected.HardPoints[point].IsDestroyed) return;
            source.Stats.Shots++;
            if (!mount.Hits.Roll(_weapons.GetHitChance(profile.DamageType, selected.Definition.ShipClass,
                    profile.GetAccuracyBias(selected.Definition.ShipClass) * source.Modifiers.AccuracyMultiplier),
                    (float)_random.NextDouble())) return;
            source.Stats.Hits++;
            double delay = mount.Definition.HasFixedFlight
                ? mount.Definition.FixedFlightSeconds
                : FlightDistance(source, profile, selected) / profile.ProjectileSpeed;
            int ticks = Math.Max(1, (int)Math.Ceiling(mount.Definition.DamageDuration / WeaponComponent.DAMAGE_TICK_INTERVAL));
            float damage = profile.Damage * profile.GetDamageBias(selected.Definition.ShipClass) *
                           source.Modifiers.DamageMultiplier *
                           _matrix.GetFactionDamageMultiplier(source.Definition.Faction, profile.DamageType) *
                           BomberTorpedoDamage.GetMultiplier(source.Definition.ShipClass, profile.Traits,
                               selected.Definition.ShipClass) *
                           SiegeDamage.GetMultiplier(source.Definition.ShipClass, selected.Definition.StructureKind);
            for (int i = 0; i < ticks; i++)
            {
                double arrival = time + delay + mount.Definition.DamageDuration * i / ticks;
                int tick = Math.Max(_tick, (int)Math.Ceiling(arrival / STEP_SECONDS - 0.000001));
                if (!_impacts.TryGetValue(tick, out List<SimImpact> queue))
                {
                    queue = _impactBuffers.Count == 0 ? new List<SimImpact>() : _impactBuffers.Pop();
                    _impacts.Add(tick, queue);
                }
                queue.Add(new SimImpact { Source = source, Target = selected, HardPointId = point,
                    DamageType = profile.DamageType, Damage = damage / ticks,
                    FromStrikecraft = source.Definition.ShipClass.IsStrikecraft() });
            }
        }

        private bool SelectTarget(SimUnit source, SimMount mount)
        {
            // A follower keeps the leader's hardpoint only while it is still a valid aim point (TargetGroup.CanTarget).
            bool follows = mount.HasQueuedTarget && !mount.Target.IsDestroyed &&
                           (!mount.Target.HardPoints[mount.TargetHardPointId].IsDestroyed || !mount.Target.HasLiveHardPoints);
            mount.HasQueuedTarget = false;
            if (follows) return true;
            mount.Target = null;
            _candidates.Clear();
            // Targets the weapon is built for come first; the others count only when none is left (WeaponTargetSelectionJob).
            bool hasPreferred = false;
            foreach (SimUnit target in _units)
            {
                ShipClass targetClass = target.Definition.ShipClass;
                if (target.IsDestroyed || target.Stats.Side == source.Stats.Side || !mount.Definition.CanEngage(targetClass)) continue;
                bool isPreferred = mount.Definition.Profile.PreferredTarget.Prefers(targetClass);
                if (isPreferred && !hasPreferred) _candidates.Clear();
                hasPreferred |= isPreferred;
                if (isPreferred == hasPreferred) _candidates.Add(target);
            }
            if (_candidates.Count == 0) return false;
            mount.Target = _policies[source.Stats.Side].Select(source, _candidates);
            mount.TargetHardPointId = SelectPoint(mount.Target, _setup.HardPointFocus);
            return true;
        }

        // Strikecraft close in, so nothing in a fight with them flies farther than the weapon reaches. Ships hold the setup distance.
        private float FlightDistance(SimUnit source, WeaponProfile profile, SimUnit target)
        {
            float distance = _setup.Distance < 0 ? source.Definition.Range : _setup.Distance;
            return source.Definition.ShipClass.IsStrikecraft() || target.Definition.ShipClass.IsStrikecraft()
                ? Math.Min(distance, profile.Range)
                : distance;
        }

        // WeaponBlast.Detonate for a fleet that holds still. Assumption: each side stands in one row in fleet order, hull to
        // hull, and the hit lands at the target's center. The target itself and squadrons take no blast damage.
        private void Detonate(SimImpact impact, double time)
        {
            WeaponProfile blast = impact.Source.BlastProfile;
            if (blast == null || blast.DamageType != impact.DamageType) return;
            foreach (SimUnit victim in _units)
            {
                if (victim == impact.Target || victim.Stats.Side != impact.Target.Stats.Side || victim.IsDestroyed ||
                    victim.Definition.ShipClass.IsStrikecraft() ||
                    Math.Abs(victim.RowPosition - impact.Target.RowPosition) - victim.Definition.NavigationRadius > blast.BlastRadius) continue;
                BattleDamageResolver.Apply(new SimImpact { Source = impact.Source, Target = victim,
                    HardPointId = SelectPoint(victim, HardPointType.Any), DamageType = impact.DamageType,
                    Damage = blast.BlastDamage * impact.Source.Modifiers.DamageMultiplier }, time, Result, _detailed);
            }
        }

        private int SelectPoint(SimUnit target, HardPointType focus)
        {
            _points.Clear();
            foreach (var point in target.HardPoints)
                if (!point.IsDestroyed && (focus == HardPointType.Any || point.HardPointType == focus)) _points.Add(point.Id);
            if (_points.Count == 0)
                foreach (var point in target.HardPoints) if (!point.IsDestroyed) _points.Add(point.Id);
            // Runtime still routes hull damage through an installed, destroyed hardpoint when all are lost.
            if (_points.Count == 0)
                foreach (var point in target.HardPoints) if (point.IsInstalled) _points.Add(point.Id);
            return _points.Count == 0 ? 0 : _points[_random.Next(_points.Count)];
        }

        private void Sample(double time)
        {
            if (!_detailed) return;
            var sample = new BattleSample { Time = time };
            foreach (SimUnit unit in _units)
                if (!unit.IsDestroyed)
                {
                    if (unit.Stats.Side == 0) { sample.HullA += unit.Hull; sample.ShieldsA += unit.Shields; }
                    else { sample.HullB += unit.Hull; sample.ShieldsB += unit.Shields; }
                }
            Result.Timeline.Add(sample);
        }

        private static ITargetPolicy Policy(BattleTargetPolicy policy) => policy switch
        {
            BattleTargetPolicy.FocusWeakest => new WeakestTargetPolicy(),
            BattleTargetPolicy.FocusStrongest => new StrongestTargetPolicy(),
            BattleTargetPolicy.Spread => new SpreadTargetPolicy(),
            BattleTargetPolicy.SameClassFirst => new SameClassTargetPolicy(),
            _ => throw new ArgumentOutOfRangeException(nameof(policy))
        };
    }
}
