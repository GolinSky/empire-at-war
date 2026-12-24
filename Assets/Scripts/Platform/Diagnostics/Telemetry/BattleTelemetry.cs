using System.Collections.Generic;
using System.Globalization;
using System.Text;
using EmpireAtWar.Battle.Combat;
using EmpireAtWar.Battle.Players;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace EmpireAtWar.Platform.Diagnostics
{
    /// <summary>
    /// Dev-only record of what each unit type really fired, dealt and lost in a battle, for comparison with the Battle Simulator.
    /// Writes persistentDataPath/BattleTelemetry/&lt;scene&gt;_&lt;time&gt;.csv on battle scene exit or quit.
    /// </summary>
    public static class BattleTelemetry
    {
#if UNITY_EDITOR || DEVELOPMENT_BUILD

        private sealed class ShooterRow
        {
            public int Shots;
            public float FirstShot = -1f;
            public float LastShot;
        }

        private sealed class ImpactRow
        {
            public int Impacts;
            public int FleetCommandImpacts;
            public double Raw;
            public double Shield;
            public double Hull;
            public int Kills;
            // Hits that arrived after their target had already died.
            public int WastedImpacts;
            public double WastedRaw;
        }

        // One weapon or super weapon hit on a dreadnought, in arrival order.
        private readonly struct HitRow
        {
            public readonly float Time;
            public readonly long TargetId;
            public readonly string Target;
            public readonly string Attacker;
            public readonly DamageType DamageType;
            public readonly float Raw;
            public readonly float ShieldLoss;
            public readonly float HullLoss;
            public readonly float ShieldsAfter;
            public readonly float HullAfter;

            public HitRow(float time, long targetId, string target, string attacker, DamageType damageType, float raw, float shieldLoss, float hullLoss, float shieldsAfter, float hullAfter)
            {
                Time = time;
                TargetId = targetId;
                Target = target;
                Attacker = attacker;
                DamageType = damageType;
                Raw = raw;
                ShieldLoss = shieldLoss;
                HullLoss = hullLoss;
                ShieldsAfter = shieldsAfter;
                HullAfter = hullAfter;
            }
        }

        private sealed class FireRow
        {
            public int Count;
            public double Seconds;
        }

        private static readonly List<HitRow> _hits = new List<HitRow>();
        private static readonly Dictionary<(FactionType, string, WeaponType, WeaponFireStep), FireRow> _fireSteps =
            new Dictionary<(FactionType, string, WeaponType, WeaponFireStep), FireRow>();
        private static readonly Dictionary<(FactionType, string), ShooterRow> _shooters =
            new Dictionary<(FactionType, string), ShooterRow>();
        private static readonly Dictionary<(FactionType, string, DamageType, FactionType, string), ImpactRow> _impacts =
            new Dictionary<(FactionType, string, DamageType, FactionType, string), ImpactRow>();
        private static string _path;
        private static SceneHandle _sceneHandle;
        private static float _startTime;
        private static bool _dirty;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void Install()
        {
            _hits.Clear();
            _fireSteps.Clear();
            _shooters.Clear();
            _impacts.Clear();
            _dirty = false;
            _path = null;
            _sceneHandle = default;
            Application.quitting -= Flush;
            Application.quitting += Flush;
            SceneManager.sceneUnloaded -= OnSceneUnloaded;
            SceneManager.sceneUnloaded += OnSceneUnloaded;
        }

        private static void EnsureSession()
        {
            if (_path != null) return;
            Scene scene = SceneManager.GetActiveScene();
            Reset(scene.name);
            _sceneHandle = scene.handle;
        }

        private static void OnSceneUnloaded(Scene scene)
        {
            if (scene.handle != _sceneHandle) return;
            Flush();
            _path = null;
            _sceneHandle = default;
        }

        private static void Reset(string sceneName)
        {
            _hits.Clear();
            _fireSteps.Clear();
            _shooters.Clear();
            _impacts.Clear();
            _dirty = false;
            _startTime = Time.unscaledTime;
            _path = TelemetryFiles.PathFor(sceneName, ".csv");
        }
#endif

        public static void RecordShot(FactionType faction, string unit)
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            EnsureSession();
            if (!_shooters.TryGetValue((faction, unit), out ShooterRow row))
                _shooters.Add((faction, unit), row = new ShooterRow());
            row.Shots++;
            float time = Time.time;
            if (row.FirstShot < 0f) row.FirstShot = time;
            row.LastShot = time;
            Touch();
#endif
        }

        public static void RecordImpact(FactionType faction, string unit, DamageType damageType, bool fleetCommand,
            FactionType targetFaction, string target, float raw, float shieldLoss, float hullLoss, bool killed)
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            EnsureSession();
            var key = (faction, unit, damageType, targetFaction, target);
            if (!_impacts.TryGetValue(key, out ImpactRow row)) _impacts.Add(key, row = new ImpactRow());
            row.Impacts++;
            if (fleetCommand) row.FleetCommandImpacts++;
            row.Raw += raw;
            row.Shield += shieldLoss;
            row.Hull += hullLoss;
            if (killed) row.Kills++;
            Touch();
#endif
        }

        /// <summary>
        /// One weapon or super weapon hit on a dreadnought (the Executor), kept in order for a time-to-kill timeline;
        /// written beside the summary as &lt;scene&gt;_&lt;time&gt;_dreadnought_hits.csv.
        /// </summary>
        public static void RecordDreadnoughtHit(long targetId, string target, string attacker, DamageType damageType, float raw, float shieldLoss, float hullLoss, float shieldsAfter, float hullAfter)
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            EnsureSession();
            _hits.Add(new HitRow(Time.time, targetId, target, attacker, damageType, raw, shieldLoss, hullLoss,
                shieldsAfter, hullAfter));
            Touch();
#endif
        }

        /// <summary>
        /// One outcome of a ready mount trying to fire, per unit type and weapon; written beside the summary as
        /// &lt;scene&gt;_&lt;time&gt;_fire.csv. <paramref name="seconds"/> is the turret turn time for TurnStarted.
        /// </summary>
        public static void RecordFireStep(FactionType faction, string unit, WeaponType weapon, WeaponFireStep step,
            float seconds = 0f)
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            EnsureSession();
            var key = (faction, unit, weapon, step);
            if (!_fireSteps.TryGetValue(key, out FireRow row)) _fireSteps.Add(key, row = new FireRow());
            row.Count++;
            row.Seconds += seconds;
            Touch();
#endif
        }

        /// <summary>A hit that arrived after its target died: the damage went nowhere.</summary>
        public static void RecordWastedImpact(FactionType faction, string unit, DamageType damageType,
            FactionType targetFaction, string target, float raw)
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            EnsureSession();
            var key = (faction, unit, damageType, targetFaction, target);
            if (!_impacts.TryGetValue(key, out ImpactRow row)) _impacts.Add(key, row = new ImpactRow());
            row.WastedImpacts++;
            row.WastedRaw += raw;
            Touch();
#endif
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        private static void Touch()
        {
            _dirty = true;
        }

        private static void Flush()
        {
            if (!_dirty) return;
            _dirty = false;
            CultureInfo invariant = CultureInfo.InvariantCulture;
            var text = new StringBuilder();
            text.AppendLine(string.Format(invariant, "# battle seconds (unscaled),{0:F0}", Time.unscaledTime - _startTime));
            text.AppendLine("section,faction,unit,damageType,targetFaction,target,impacts,fleetCommandImpacts,rawDamage,shieldLoss,hullLoss,effective/raw,kills,shots,activeSeconds,wastedImpacts,wastedRawDamage");
            foreach (KeyValuePair<(FactionType, string), ShooterRow> pair in _shooters)
                text.AppendLine(string.Format(invariant, "shots,{0},{1},,,,,,,,,,,{2},{3:F0},,",
                    FactionLogKeys.Get(pair.Key.Item1), pair.Key.Item2, pair.Value.Shots, pair.Value.LastShot - pair.Value.FirstShot));
            foreach (KeyValuePair<(FactionType, string, DamageType, FactionType, string), ImpactRow> pair in _impacts)
            {
                ImpactRow row = pair.Value;
                text.AppendLine(string.Format(invariant, "impact,{0},{1},{2},{3},{4},{5},{6},{7:F0},{8:F0},{9:F0},{10:F3},{11},,,{12},{13:F0}",
                    FactionLogKeys.Get(pair.Key.Item1), pair.Key.Item2, CombatLogKeys.Get(pair.Key.Item3), FactionLogKeys.Get(pair.Key.Item4), pair.Key.Item5, row.Impacts,
                    row.FleetCommandImpacts, row.Raw, row.Shield, row.Hull,
                    row.Raw > 0 ? (row.Shield + row.Hull) / row.Raw : 0, row.Kills, row.WastedImpacts, row.WastedRaw));
            }

            TelemetryFiles.Write(_path, text.ToString());
            if (_hits.Count > 0) WriteHits(invariant);
            if (_fireSteps.Count > 0) WriteFireSteps(invariant);
        }

        private static void WriteFireSteps(CultureInfo invariant)
        {
            var text = new StringBuilder();
            text.AppendLine("faction,unit,weapon,step,count,seconds");
            foreach (KeyValuePair<(FactionType, string, WeaponType, WeaponFireStep), FireRow> pair in _fireSteps)
                text.AppendLine(string.Format(invariant, "{0},{1},{2},{3},{4},{5:F1}",
                    FactionLogKeys.Get(pair.Key.Item1), pair.Key.Item2, CombatLogKeys.Get(pair.Key.Item3), pair.Key.Item4, pair.Value.Count, pair.Value.Seconds));
            TelemetryFiles.Write(System.IO.Path.ChangeExtension(_path, null) + "_fire.csv", text.ToString());
        }

        private static void WriteHits(CultureInfo invariant)
        {
            var text = new StringBuilder();
            text.AppendLine("time,targetId,target,attacker,damageType,rawDamage,shieldLoss,hullLoss,shieldsAfter,hullAfter");
            foreach (HitRow hit in _hits)
                text.AppendLine(string.Format(invariant, "{0:F2},{1},{2},{3},{4},{5:F0},{6:F0},{7:F0},{8:F0},{9:F0}",
                    hit.Time, hit.TargetId, hit.Target, hit.Attacker, CombatLogKeys.Get(hit.DamageType), hit.Raw,
                    hit.ShieldLoss, hit.HullLoss, hit.ShieldsAfter, hit.HullAfter));
            TelemetryFiles.Write(System.IO.Path.ChangeExtension(_path, null) + "_dreadnought_hits.csv", text.ToString());
        }
#endif
    }
}
