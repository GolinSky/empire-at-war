using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Text;
using UnityEngine.AddressableAssets;
using UnityEngine.ResourceManagement.ResourceLocations;
using Time = UnityEngine.Time;

/// <summary>
/// Names every Addressables load that starts during a running battle. Start(path) hooks
/// ResourceManager.InternalIdTransformFunc and appends one row per load:
///   frame,realtime,kind,internalId,callers
/// kind = sync when a CachedAssetService.Load (WaitForCompletion) is on the stack, else async.
/// callers = the first game frames above Addressables and CachedAssetService. Stop() restores the previous hook.
/// Each script run compiles a new assembly: call Remote("Stop") from a later run. Diagnostic only.
/// </summary>
public static class TraceSyncAssetLoads
{
    private const int CALLER_FRAMES = 6;

    private static StreamWriter _writer;
    private static Func<IResourceLocation, string> _previous;
    private static int _sync;
    private static int _async;

    public static object Start(string path)
    {
        if (_writer != null) return "already running";
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        _writer = new StreamWriter(path, false) { AutoFlush = true };
        _writer.WriteLine("frame,realtime,kind,internalId,callers");
        _previous = Addressables.ResourceManager.InternalIdTransformFunc;
        Addressables.ResourceManager.InternalIdTransformFunc = Transform;
        return new { path };
    }

    public static object Remote(string method)
    {
        foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
        {
            Type type = assembly.GetType(nameof(TraceSyncAssetLoads));
            if (type == null || type == typeof(TraceSyncAssetLoads)) continue;
            if (type.GetField("_writer", BindingFlags.NonPublic | BindingFlags.Static).GetValue(null) == null) continue;
            return type.GetMethod(method, BindingFlags.Public | BindingFlags.Static).Invoke(null, null);
        }
        return "no running instance";
    }

    public static object Stop()
    {
        if (_writer == null) return "not running";
        Addressables.ResourceManager.InternalIdTransformFunc = _previous;
        _writer.Dispose();
        _writer = null;
        return new { _sync, _async };
    }

    private static string Transform(IResourceLocation location)
    {
        string id = _previous != null ? _previous(location) : location.InternalId;
        StackFrame[] frames = new StackTrace(1, false).GetFrames();
        bool sync = false;
        StringBuilder callers = new StringBuilder();
        int written = 0;
        foreach (StackFrame frame in frames)
        {
            MethodBase method = frame.GetMethod();
            Type type = method?.DeclaringType;
            if (type == null) continue;
            if (type.Name == "CachedAssetService" && method.Name == "Load") sync = true;
            string space = type.Namespace ?? string.Empty;
            if (written >= CALLER_FRAMES || !space.StartsWith("EmpireAtWar") || type.Name == "CachedAssetService") continue;
            if (written++ > 0) callers.Append(" < ");
            callers.Append(type.Name).Append('.').Append(method.Name);
        }
        if (sync) _sync++;
        else _async++;
        _writer?.WriteLine($"{Time.frameCount},{Time.realtimeSinceStartup:F2},{(sync ? "sync" : "async")},{id},{callers}");
        return id;
    }
}
