using System;
using System.Collections.Generic;

namespace BeatOrbit;

internal static class GraphResolution
{
    internal const int SampleCount = 360;
    private static readonly int[] Counts = { 30, 45, 60, 90, 120, 180, 360 };

    internal static int ManualCount => Math.Max(30, Math.Min(SampleCount, Plugin.Settings.GraphSegments));

    internal static float[] Adapt(IReadOnlyList<float> values, IReadOnlyList<float> activity, string metric, float duration)
    {
        if (values.Count != SampleCount || activity.Count != SampleCount || !float.IsFinite(duration) || duration <= 0)
            return Array.Empty<float>();

        var density = metric is GraphSources.Density or GraphSources.AverageSps;
        var sum = 0d;
        var occupied = 0;
        var transitions = 0;
        var peak = 0f;
        for (var i = 0; i < activity.Count; i++)
        {
            var value = activity[i];
            sum += value;
            peak = Math.Max(peak, value);
            if (value > 0) occupied++;
            if (i > 0 && (value > 0) != (activity[i - 1] > 0)) transitions++;
        }

        var mean = sum / SampleCount;
        var peaks = 0;
        for (var i = 1; i < activity.Count - 1; i++)
        {
            var value = activity[i];
            if (value > mean * 1.5 && value > activity[i - 1] && value >= activity[i + 1])
                peaks++;
        }
        var contrast = mean > 0 ? Math.Min(3, peak / mean) - 1 : 0;
        var target = duration / 2.4 + transitions * 0.4 + Math.Min(30, peaks) + contrast * 12;
        // Density is expressed in objects per second. Scanner values are peak scores, so their magnitude
        // cannot estimate an object count; use the fraction of occupied time bins for those sources.
        target *= density
            ? Math.Clamp(Math.Sqrt(mean / 4), 0.4, 2)
            : Math.Clamp(0.5 + (double)occupied / SampleCount, 0.5, 1.5);

        var count = Counts[0];
        foreach (var candidate in Counts)
        {
            if (candidate > target) break;
            count = candidate;
        }

        var result = new float[count];
        var width = SampleCount / count;
        for (var i = 0; i < count; i++)
        {
            var total = 0d;
            var weight = 0d;
            var maximum = 0f;
            for (var j = i * width; j < (i + 1) * width; j++)
            {
                var value = values[j];
                maximum = Math.Max(maximum, value);
                // The source reports active-window SPS. Weight by activity to keep rests
                // from lowering that estimate when combining neighboring windows.
                var sampleWeight = metric == GraphSources.AverageSps ? activity[j] : 1;
                total += value * sampleWeight;
                weight += sampleWeight;
            }
            result[i] = density ? (weight > 0 ? (float)(total / weight) : 0) : maximum;
        }
        return result;
    }
}
