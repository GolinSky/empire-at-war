using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Text;
using EmpireAtWar.Battle.EnemyAi;
using EmpireAtWar.Composition;
using Unity.Profiling;
using VContainer;
using Debug = UnityEngine.Debug;
using Object = UnityEngine.Object;
using Time = UnityEngine.Time;

/// <summary>
/// Enemy AI spike attribution in a running battle. Start(path, unitMs, frameMs) wraps every EnemyAiScheduler
/// work unit with a stopwatch + allocation counter and appends to path:
///   unit,frame,clock,owner,method,ms,allocBytes   for one unit over unitMs
///   frame,frame,clock,units,starvedRuns,totalMs,allocBytes,markers...   for a frame whose AI units total over frameMs
///   marker rows: previous frame's EnemyAI.* marker totals (ProfilerRecorder), written when the scheduler frame is slow.
/// Stop() restores the original delegates. Diagnostic only; never changes AI decisions.
/// </summary>
public static class ProfileEnemyAiUnits
{
    private static readonly string[] MARKERS =
    {
        "EnemyAI.Scheduler.Tick", "EnemyAI.WorldSnapshot.Rebuild", "EnemyAI.Ship.AssessStation", "EnemyAI.Ship.Reconcile",
        "EnemyAI.Ship.PatrolSample", "EnemyAI.Ship.PatrolSelect", "EnemyAI.Ship.Telemetry", "EnemyAI.Ship.Build",
        "EnemyAI.Ship.Executor", "EnemyAI.Ship.CaptureProbe", "EnemyAI.Context.SelectCaptureObjective",
        "EnemyAI.Context.FindRaidTarget", "EnemyAI.Context.ForceBuilds", "EnemyAI.Context.BuildBaseThreat",
        "EnemyAI.Context.AddTargetForce", "EnemyAI.Production.Evaluate", "EnemyAI.Placement.TryGetPosition",
        "EnemyAI.Placement.Map", "EnemyAI.Placement.ThreatSnapshot", "EnemyAI.Placement.IsPlacementSafe",
        "EnemyAI.Placement.Near", "EnemyAI.Placement.Zones", "EnemyAI.Placement.ScoutTarget",
        "EnemyAI.Situation.TeamPicture", "EnemyAI.Situation.Station", "EnemyAI.Situation.HumanAllies",
        "EnemyAI.Situation.Armada", "EnemyAI.Situation.TeamForces", "EnemyAI.Situation.Nearby",
        "EnemyAI.Situation.Recovery"
    };

    private const BindingFlags ANY = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;

    private sealed class State
    {
        public string Path;
        public double UnitMs;
        public double FrameMs;
        public EnemyAiScheduler Scheduler;
        public readonly Dictionary<object, Action> Originals = new Dictionary<object, Action>();
        public readonly List<ProfilerRecorder> Recorders = new List<ProfilerRecorder>();
        public readonly StringBuilder Buffer = new StringBuilder();
        public int Frame = -1;
        public int Units;
        public int StarvedAtFrameStart;
        public double TotalMs;
        public long Alloc;
        public double MaxMs;
        public int SlowFrames;
        public int SlowUnits;
    }

    private static State _state;

    public static object Start(string path, double unitMs, double frameMs)
    {
        if (_state != null) Stop();
        var scope = Object.FindAnyObjectByType<BattleScope>();
        var state = new State { Path = path, UnitMs = unitMs, FrameMs = frameMs, Scheduler = scope.Container.Resolve<EnemyAiScheduler>() };
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path));
        foreach (string marker in MARKERS)
            state.Recorders.Add(ProfilerRecorder.StartNew(new ProfilerCategory("Scripts"), marker));

        var items = (System.Collections.IList)typeof(EnemyAiScheduler).GetField("_items", ANY).GetValue(state.Scheduler);
        FieldInfo runField = typeof(EnemyAiScheduler.WorkHandle).GetField("RunUnit", ANY);
        FieldInfo ownerField = typeof(EnemyAiScheduler.WorkHandle).GetField("Owner", ANY);
        foreach (object handle in items)
        {
            var original = (Action)runField.GetValue(handle);
            string owner = ownerField.GetValue(handle).ToString();
            string method = original.Method.DeclaringType.Name + "." + original.Method.Name;
            state.Originals[handle] = original;
            runField.SetValue(handle, (Action)(() => Run(state, original, owner, method)));
        }

        File.AppendAllText(path, $"start,{DateTime.UtcNow:o},{items.Count} units,unitMs={unitMs},frameMs={frameMs}\n");
        _state = state;
        return new { wrapped = items.Count, path };
    }

    /// <summary>Calls Stop or FlushNow on the instance started by an earlier `script run` (each run compiles a new assembly).</summary>
    public static object Remote(string method)
    {
        foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
        {
            Type type = assembly.GetType(nameof(ProfileEnemyAiUnits));
            if (type == null || type == typeof(ProfileEnemyAiUnits)) continue;
            if (type.GetField("_state", BindingFlags.NonPublic | BindingFlags.Static).GetValue(null) == null) continue;
            return type.GetMethod(method, BindingFlags.Public | BindingFlags.Static).Invoke(null, null);
        }
        return "no running instance";
    }

    public static object FlushNow()
    {
        if (_state == null) return "not running";
        Flush(_state);
        return new { _state.SlowFrames, _state.SlowUnits, _state.MaxMs };
    }

    public static object Stop()
    {
        State state = _state;
        if (state == null) return "not running";
        Flush(state);
        var items = (System.Collections.IList)typeof(EnemyAiScheduler).GetField("_items", ANY).GetValue(state.Scheduler);
        FieldInfo runField = typeof(EnemyAiScheduler.WorkHandle).GetField("RunUnit", ANY);
        foreach (var pair in state.Originals) runField.SetValue(pair.Key, pair.Value);
        foreach (ProfilerRecorder recorder in state.Recorders) recorder.Dispose();
        _state = null;
        return new { restored = state.Originals.Count, state.SlowFrames, state.SlowUnits, state.MaxMs, itemsNow = items.Count };
    }

    private static void Run(State state, Action original, string owner, string method)
    {
        int frame = Time.frameCount;
        if (frame != state.Frame) BeginFrame(state, frame);
        long allocBefore = GC.GetAllocatedBytesForCurrentThread();
        long start = Stopwatch.GetTimestamp();
        original();
        double ms = (Stopwatch.GetTimestamp() - start) * 1000.0 / Stopwatch.Frequency;
        long alloc = GC.GetAllocatedBytesForCurrentThread() - allocBefore;
        state.Units++;
        state.TotalMs += ms;
        state.Alloc += alloc;
        if (ms > state.MaxMs) state.MaxMs = ms;
        if (ms >= state.UnitMs)
        {
            state.SlowUnits++;
            state.Buffer.Append($"unit,{frame},{state.Scheduler.BattleClock:F1},{owner},{method},{ms:F2},{alloc}\n");
        }
    }

    private static void BeginFrame(State state, int frame)
    {
        if (state.Frame >= 0 && state.TotalMs >= state.FrameMs)
        {
            state.SlowFrames++;
            state.Buffer.Append($"frame,{state.Frame},{state.Scheduler.BattleClock:F1},{state.Units},{state.Scheduler.StarvationRunCount - state.StarvedAtFrameStart},{state.TotalMs:F2},{state.Alloc}");
            // Recorders hold the last completed frame = the slow frame when units run every frame; label as approximate.
            for (int i = 0; i < MARKERS.Length; i++)
            {
                double markerMs = state.Recorders[i].LastValue / 1e6;
                if (markerMs >= 1.0) state.Buffer.Append($",{MARKERS[i]}={markerMs:F1}");
            }
            state.Buffer.Append('\n');
        }

        state.Frame = frame;
        state.Units = 0;
        state.TotalMs = 0;
        state.Alloc = 0;
        state.StarvedAtFrameStart = state.Scheduler.StarvationRunCount;
        if (state.Buffer.Length > 0) Flush(state);
    }

    private static void Flush(State state)
    {
        if (state.Buffer.Length == 0) return;
        try
        {
            File.AppendAllText(state.Path, state.Buffer.ToString());
        }
        catch (IOException exception)
        {
            // Diagnostic file only; a failed append loses these rows but must not break the AI unit that triggered it.
            Debug.LogWarning("ProfileEnemyAiUnits append failed: " + exception.Message);
        }
        state.Buffer.Clear();
    }
}
