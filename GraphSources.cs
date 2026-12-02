using System;
using System.Collections.Generic;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using IPA.Loader;

namespace BeatOrbit;

internal sealed class GraphSources
{
    internal const string None = "None";
    internal const string Density = "Density";
    internal const string AverageSps = "Average SPS";
    internal const string Pass = "Pass";
    internal const string Tech = "Tech";

    private static GraphSources? _shared;
    private readonly Assembly? _insightAssembly;
    private readonly Assembly? _scannerAssembly;
    internal BeatInsightSource Insight { get; }
    private BeatmapScannerSource Scanner { get; }

    // Called at menu/gameplay entry, after BSIPA has loaded the enabled plugins.
    internal static GraphSources Shared
    {
        get
        {
            var insightAssembly = PluginManager.GetPluginFromId("BeatInsight")?.Assembly;
            var scanner = PluginManager.GetPluginFromId("BeatmapScanner");
            var scannerAssembly = scanner?.Assembly;
            if (_shared == null || _shared._insightAssembly != insightAssembly || _shared._scannerAssembly != scannerAssembly)
                _shared = new GraphSources(insightAssembly, scanner, scannerAssembly);
            return _shared;
        }
    }

    private GraphSources(Assembly? insightAssembly, PluginMetadata? scanner, Assembly? scannerAssembly)
    {
        _insightAssembly = insightAssembly;
        _scannerAssembly = scannerAssembly;
        Insight = new BeatInsightSource(insightAssembly);
        Scanner = new BeatmapScannerSource(scanner, scannerAssembly);
    }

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

    internal bool SupportsResolution(string metric) => metric switch
    {
        Pass or Tech => Scanner.IsAvailable,
        Density or AverageSps => Insight.SupportsSegmentCount,
        _ => false
    };

    internal bool UsesAuto(string metric) =>
        SupportsResolution(metric) && Plugin.Settings.GraphResolutionMode == "Auto";

    internal int SegmentsFor(string metric) => UsesAuto(metric)
        ? GraphResolution.SampleCount : SupportsResolution(metric) ? GraphResolution.ManualCount : 90;

    internal async Task<OrbitAnalysis?> Analyze(BeatmapLevelsModel? model, BeatmapKey key, float duration, CancellationToken token)
    {
        try
        {
            var metric = Selected;
            var adaptive = UsesAuto(metric);
            var segments = SegmentsFor(metric);
            var history = Insight.SupportsMapAnalysis && Plugin.Settings.ShowDeaths;
            var useInsightGraph = metric is Density or AverageSps;
            var insightTask = model != null && (useInsightGraph || history)
                ? Insight.Analyze(model, key, useInsightGraph ? metric : None, useInsightGraph ? segments : 90,
                    useInsightGraph && adaptive, token)
                : Task.FromResult<OrbitAnalysis?>(null);
            var scannerTask = metric is Pass or Tech
                ? Scanner.ReadAsync(key, duration, segments, metric == Tech, token)
                : Task.FromResult(Array.Empty<float>());

            await Task.WhenAll(insightTask, scannerTask);
            token.ThrowIfCancellationRequested();
            var insight = await insightTask;
            if (metric is not (Pass or Tech)) return insight;
            var series = await scannerTask;
            if (adaptive && series.Length == GraphResolution.SampleCount)
                series = GraphResolution.Adapt(series, series, metric, duration);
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
