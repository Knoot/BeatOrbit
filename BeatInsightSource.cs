using System;
using System.Collections;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;

namespace BeatOrbit;

internal sealed class BeatInsightSource
{
    private static readonly ConcurrentDictionary<(Type Type, string Name), PropertyInfo?> Properties = new();
    private readonly MethodInfo? _mapAnalysis;
    private readonly MethodInfo? _density;
    private readonly MethodInfo? _segmentedDensity;
    private readonly Type? _metrics;

    internal bool SupportsMapAnalysis => _mapAnalysis != null;
    internal bool SupportsSegmentCount => SupportsMapAnalysis || _segmentedDensity != null;
    internal bool SupportsDensity => SupportsSegmentCount || _density != null;

    internal BeatInsightSource(Assembly? assembly)
    {
        if (assembly == null) return;

        var analysis = assembly.GetType("BeatInsight.Mod.MapAnalysisApi");
        _metrics = assembly.GetType("BeatInsight.Mod.MapMetrics");
        if (VersionOne(analysis) && _metrics is { IsEnum: true })
            _mapAnalysis = analysis!.GetMethod("AnalyzeAsync", new[]
            {
                typeof(BeatmapLevelsModel), typeof(BeatmapKey), _metrics, typeof(int), typeof(CancellationToken)
            });

        var density = assembly.GetType("BeatInsight.Mod.DensityApi");
        if (VersionOne(density))
        {
            _density = density!.GetMethod("AnalyzeAsync", new[]
            {
                typeof(BeatmapLevelsModel), typeof(BeatmapKey), typeof(CancellationToken)
            });
            _segmentedDensity = density.GetMethod("AnalyzeAsync", new[]
            {
                typeof(BeatmapLevelsModel), typeof(BeatmapKey), typeof(int), typeof(CancellationToken)
            });
        }
    }

    internal async Task<OrbitAnalysis?> Analyze(BeatmapLevelsModel model, BeatmapKey key, string metric,
        int segmentCount, bool adaptive, CancellationToken token)
    {
        try
        {
            if (_mapAnalysis != null)
            {
                var swings = metric == GraphSources.AverageSps;
                var deaths = Plugin.Settings.ShowDeaths;
                var names = new List<string>();
                if (metric != GraphSources.None) names.Add("Timeline");
                if (swings) names.Add("Average");
                if (deaths) names.AddRange(new[] { "OwnDeaths", "ImportedDeaths" });
                if (names.Count == 0) return null;
                var result = await Invoke(_mapAnalysis, new object[] { model, key, Enum.Parse(_metrics!, string.Join(", ", names)), segmentCount, token });
                token.ThrowIfCancellationRequested();
                var timeline = Read(result, "Timeline");
                var activity = ReadDensity(timeline);
                var density = activity;
                // BeatInsight reports active-window averages independently by hand.
                // Their sum is a display estimate, not an exact combined window statistic.
                if (swings && Read(result, "Average") is IEnumerable averages)
                {
                    var values = new List<float>();
                    foreach (var average in averages)
                        if (Read(average, "Left") is double left && Read(average, "Right") is double right)
                            values.Add((float)(left + right));
                    if (values.Count == segmentCount) density = values;
                }

                var markers = new List<OrbitDeathMarker>();
                if (deaths && Read(result, "DeathMarkers") is IEnumerable history)
                {
                    var duration = Read(result, "DurationSeconds") as float?;
                    foreach (var marker in history)
                    {
                        var position = Read(marker, "NormalizedPosition") as double?;
                        if (position == null && duration > 0 && Read(marker, "SongTimeSeconds") is double seconds)
                            position = seconds / duration.Value;
                        if (position is >= 0 and <= 1)
                            markers.Add(new OrbitDeathMarker((float)position.Value, Read(marker, "Source") as string == "legacy"));
                    }
                }

                var length = Read(result, "DurationSeconds") as float?;
                if (adaptive && length is float secondsTotal && activity.Count == GraphResolution.SampleCount)
                    density = GraphResolution.Adapt(density, activity, density == activity ? GraphSources.Density : metric, secondsTotal);
                return new OrbitAnalysis(length, density, markers);
            }

            if (_segmentedDensity != null || _density != null)
            {
                var result = _segmentedDensity != null
                    ? await Invoke(_segmentedDensity, new object[] { model, key, segmentCount, token })
                    : await Invoke(_density!, new object[] { model, key, token });
                token.ThrowIfCancellationRequested();
                var length = Read(result, "DurationSeconds") as float?;
                var density = ReadDensity(result);
                if (adaptive && length is float secondsTotal && density.Count == GraphResolution.SampleCount)
                    density = GraphResolution.Adapt(density, density, metric, secondsTotal);
                return new OrbitAnalysis(length, density, Array.Empty<OrbitDeathMarker>());
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception error)
        {
            Plugin.Log.Warn($"BeatOrbit data unavailable: {error.GetBaseException().Message}");
        }
        return null;
    }

    private static bool VersionOne(Type? type) =>
        type?.GetField("ContractVersion")?.GetRawConstantValue() is 1;

    private static async Task<object?> Invoke(MethodInfo method, object[] parameters)
    {
        var task = (Task)method.Invoke(null, parameters)!;
        await task;
        return Read(task, "Result");
    }

    private static object? Read(object? source, string property) =>
        source == null ? null : Properties.GetOrAdd((source.GetType(), property),
            static key => key.Type.GetProperty(key.Name))?.GetValue(source);

    private static IReadOnlyList<float> ReadDensity(object? timeline) =>
        Read(timeline, "Status")?.ToString() == "Available" &&
        Read(timeline, "Segments") is IReadOnlyList<float> values ? values : Array.Empty<float>();
}

internal sealed class OrbitAnalysis
{
    internal float? Duration { get; }
    internal IReadOnlyList<float> Values { get; }
    internal IReadOnlyList<OrbitDeathMarker> Deaths { get; }

    internal OrbitAnalysis(float? duration, IReadOnlyList<float> values, IReadOnlyList<OrbitDeathMarker> deaths)
    {
        Duration = duration;
        Values = values;
        Deaths = deaths;
    }
}

internal readonly struct OrbitDeathMarker
{
    internal readonly float Position;
    internal readonly bool Imported;
    internal readonly bool SharesSegment;

    internal OrbitDeathMarker(float position, bool imported, bool sharesSegment = false)
    {
        Position = position;
        Imported = imported;
        SharesSegment = sharesSegment;
    }
}
