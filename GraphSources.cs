using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace BeatOrbit;

internal sealed class GraphSources
{
    internal const string None = "None";
    internal const string Density = "Density";
    internal const string AverageSps = "Average SPS";
    internal const string Pass = "Pass";
    internal const string Tech = "Tech";

    internal BeatInsightSource Insight { get; } = new();
    private BeatmapScannerSource Scanner { get; } = new();

    internal bool HasGraph => Insight.SupportsDensity || Scanner.IsAvailable;
    internal bool HasSegmentCount => Insight.SupportsSegmentCount || Scanner.IsAvailable;

    internal object[] Options
    {
        get
        {
            var options = new List<object> { None };
            if (Insight.SupportsDensity) options.Add(Density);
            if (Insight.SupportsMapAnalysis) options.Add(AverageSps);
            if (Scanner.IsAvailable)
            {
                options.Add(Pass);
                options.Add(Tech);
            }
            return options.ToArray();
        }
    }

    internal string Selected
    {
        get
        {
            var settings = Plugin.Settings;
            var available = settings.GraphMetric switch
            {
                Density => Insight.SupportsDensity,
                AverageSps => Insight.SupportsMapAnalysis,
                Pass or Tech => Scanner.IsAvailable,
                None => true,
                _ => false
            };
            if (!available) settings.GraphMetric = None;
            return settings.GraphMetric;
        }
    }

    internal int SegmentsFor(string metric) => metric is Pass or Tech
        ? BeatInsightSource.ConfiguredSegmentCount : Insight.SegmentCount;

    internal async Task<OrbitAnalysis?> Analyze(BeatmapLevelsModel? model, BeatmapKey key, float duration, CancellationToken token)
    {
        try
        {
            var metric = Selected;
            var history = Insight.SupportsMapAnalysis && Plugin.Settings.ShowDeaths;
            var useInsightGraph = metric is Density or AverageSps;
            var insightTask = model != null && (useInsightGraph || history)
                ? Insight.Analyze(model, key, useInsightGraph ? metric : None, token)
                : Task.FromResult<OrbitAnalysis?>(null);
            var scannerTask = metric is Pass or Tech
                ? Scanner.ReadAsync(key, duration, SegmentsFor(metric), metric == Tech, token)
                : Task.FromResult(Array.Empty<float>());

            await Task.WhenAll(insightTask, scannerTask);
            token.ThrowIfCancellationRequested();
            var insight = await insightTask;
            if (metric is not (Pass or Tech)) return insight;
            var series = await scannerTask;
            return new OrbitAnalysis(duration, series, insight?.Deaths ?? Array.Empty<OrbitDeathMarker>());
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { }
        catch (Exception error)
        {
            Plugin.Log.Warn($"BeatOrbit graph unavailable: {error.GetBaseException().Message}");
        }
        return null;
    }
}
