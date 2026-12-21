using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using UnityEditor;
using UnityEditor.Profiling;
using UnityEditorInternal;
using UnityEngine.Profiling;

/// <summary>
/// Editor Play Mode spike attribution. Start(path, thresholdMs, targets) records the Profiler and, for every new frame,
/// finds main-thread samples whose name contains one of the comma-separated targets and whose total time is at
/// least thresholdMs; writes that sample's child-marker tree (children over 0.5 ms, 8 levels) to path.
/// Only items over the threshold are expanded on the way down, so a quiet frame costs little.
/// Each script run compiles a new assembly: call Remote("Stop") from a later run. Diagnostic only.
/// </summary>
public static class TraceSystemSpikes
{
    private const float CHILD_MS = 0.5f;
    private const int CHILD_DEPTH = 8;
    private const int MAX_PATH_DEPTH = 24;

    private static StreamWriter _writer;
    private static string[] _targets;
    private static float _threshold;
    private static int _nextFrame;
    private static int _spikes;
    private static readonly List<int> _children = new List<int>();

    public static object Start(string path, float thresholdMs, string targets)
    {
        if (_writer != null) return "already running";
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        _writer = new StreamWriter(path, false) { AutoFlush = true };
        _targets = targets.Split(',');
        _threshold = thresholdMs;
        ProfilerDriver.ClearAllFrames();
        ProfilerDriver.profileEditor = false;
        ProfilerDriver.enabled = true;
        Profiler.enabled = true;
        _nextFrame = -1;
        EditorApplication.update += Poll;
        return new { path, thresholdMs, targets = _targets.Length };
    }

    public static object Remote(string method)
    {
        foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
        {
            Type type = assembly.GetType(nameof(TraceSystemSpikes));
            if (type == null || type == typeof(TraceSystemSpikes)) continue;
            if (type.GetField("_writer", BindingFlags.NonPublic | BindingFlags.Static).GetValue(null) == null) continue;
            return type.GetMethod(method, BindingFlags.Public | BindingFlags.Static).Invoke(null, null);
        }
        return "no running instance";
    }

    public static object Stop()
    {
        if (_writer == null) return "not running";
        EditorApplication.update -= Poll;
        ProfilerDriver.enabled = false;
        Profiler.enabled = false;
        _writer.Dispose();
        _writer = null;
        return new { _spikes };
    }

    private static void Poll()
    {
        int last = ProfilerDriver.lastFrameIndex;
        int first = Math.Max(ProfilerDriver.firstFrameIndex, _nextFrame);
        if (last < 0 || first < 0) { _nextFrame = last; return; }
        for (int frame = first; frame <= last; frame++)
        {
            using (HierarchyFrameDataView view = ProfilerDriver.GetHierarchyFrameDataView(frame, 0,
                       HierarchyFrameDataView.ViewModes.Default, HierarchyFrameDataView.columnTotalTime, false))
            {
                if (view == null || !view.valid) continue;
                Search(view, view.GetRootItemID(), 0, frame);
            }
        }
        _nextFrame = last + 1;
    }

    private static void Search(HierarchyFrameDataView view, int item, int depth, int frame)
    {
        if (depth > MAX_PATH_DEPTH) return;
        var children = new List<int>();
        view.GetItemChildren(item, children);
        foreach (int child in children)
        {
            float total = view.GetItemColumnDataAsFloat(child, HierarchyFrameDataView.columnTotalTime);
            if (total < _threshold) continue;
            string name = view.GetItemName(child);
            if (IsTarget(name))
            {
                Dump(view, child, frame, name, total);
                continue;
            }
            Search(view, child, depth + 1, frame);
        }
    }

    private static bool IsTarget(string name)
    {
        foreach (string target in _targets)
        {
            if (name.Contains(target)) return true;
        }
        return false;
    }

    private static void Dump(HierarchyFrameDataView view, int item, int frame, string name, float total)
    {
        _spikes++;
        var text = new StringBuilder();
        text.Append("SPIKE frame=").Append(frame).Append(" ms=").Append(total.ToString("F1"))
            .Append(" gcKB=").Append((view.GetItemColumnDataAsFloat(item, HierarchyFrameDataView.columnGcMemory) / 1024f).ToString("F0"))
            .Append(' ').Append(name).Append('\n');
        DumpChildren(view, item, 1, text);
        _writer.Write(text.ToString());
    }

    private static void DumpChildren(HierarchyFrameDataView view, int item, int depth, StringBuilder text)
    {
        if (depth > CHILD_DEPTH) return;
        var children = new List<int>();
        view.GetItemChildren(item, children);
        foreach (int child in children)
        {
            float total = view.GetItemColumnDataAsFloat(child, HierarchyFrameDataView.columnTotalTime);
            if (total < CHILD_MS) continue;
            float self = view.GetItemColumnDataAsFloat(child, HierarchyFrameDataView.columnSelfTime);
            int calls = (int)view.GetItemColumnDataAsFloat(child, HierarchyFrameDataView.columnCalls);
            text.Append(' ', depth * 2).Append(total.ToString("F1")).Append(" self ").Append(self.ToString("F1"))
                .Append(" x").Append(calls).Append(' ').Append(view.GetItemName(child)).Append('\n');
            DumpChildren(view, child, depth + 1, text);
        }
    }
}
