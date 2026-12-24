using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor.Profiling;
using UnityEditorInternal;

// Read-only: groups the GC allocations under one profiler marker of a saved capture by call stack.
public static class DumpAllocStacks
{
    public static string Run(string capture, string marker, string output)
    {
        ProfilerDriver.LoadProfile(capture, false);
        var groups = new Dictionary<string, long[]>();
        var stack = new List<ulong>();
        int markerSamples = 0;
        long totalBytes = 0;
        int totalAllocations = 0;
        for (int frame = ProfilerDriver.firstFrameIndex; frame <= ProfilerDriver.lastFrameIndex; frame++)
        {
            using (RawFrameDataView view = ProfilerDriver.GetRawFrameDataView(frame, 0))
            {
                if (view == null || !view.valid) continue;
                int markerId = view.GetMarkerId(marker);
                int allocId = view.GetMarkerId("GC.Alloc");
                if (markerId == FrameDataView.invalidMarkerId) continue;
                int count = view.sampleCount;
                for (int i = 0; i < count; i++)
                {
                    if (view.GetSampleMarkerId(i) != markerId) continue;
                    markerSamples++;
                    int end = SubtreeEnd(view, i);
                    for (int j = i + 1; j < end; j++)
                    {
                        if (view.GetSampleMarkerId(j) != allocId) continue;
                        long bytes = view.GetSampleMetadataCount(j) > 0 ? view.GetSampleMetadataAsLong(j, 0) : 0;
                        stack.Clear();
                        view.GetSampleCallstack(j, stack);
                        string key = string.Join(" ", stack.Take(40).Select(address => address.ToString("x")));
                        if (!groups.TryGetValue(key, out long[] group))
                        {
                            group = new long[2];
                            groups.Add(key, group);
                        }

                        group[0]++;
                        group[1] += bytes;
                        totalBytes += bytes;
                        totalAllocations++;
                    }

                    i = end - 1;
                }
            }
        }

        var text = new StringBuilder();
        foreach (KeyValuePair<string, long[]> group in groups.OrderByDescending(group => group.Value[1]))
            text.Append(group.Value[0]).Append('\t').Append(group.Value[1]).Append('\t').Append(group.Key).Append('\n');
        File.WriteAllText(output, text.ToString());
        return $"marker samples {markerSamples}, allocations {totalAllocations}, bytes {totalBytes}, stacks {groups.Count}";
    }

    private static int SubtreeEnd(RawFrameDataView view, int index)
    {
        int end = index + 1;
        int children = view.GetSampleChildrenCount(index);
        for (int child = 0; child < children; child++) end = SubtreeEnd(view, end);
        return end;
    }
}
