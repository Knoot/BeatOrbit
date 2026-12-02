using UnityEngine;

namespace BeatOrbit;

internal enum OrbitColor
{
    Timer,
    Duration,
    Percent,
    RingPassed,
    RingFuture,
    BelowBest,
    GraphPassed,
    Pointer,
    OwnDeath,
    ImportedDeath,
    SpectrumStart,
    SpectrumEnd,
    SSPlus,
    SS,
    SPlus,
    S,
    A,
    B,
    C,
    D,
    E,
}

internal static class OrbitAppearance
{
    internal const int SpectrumBars = 48;
    internal const string RemainingWithoutPercent = "Remaining without percent";
    internal static readonly string[] TimerModes =
        { "Elapsed", "Remaining", RemainingWithoutPercent, "Percent", "Elapsed only", "Remaining only" };
    internal static readonly string[] ColorModes = { "Static", "Accuracy", "Personal Best", "Accuracy + PB" };
    internal static readonly string[] SpectrumPalettes = { "Standard", "Ocean", "Sunset", "Mono", "Custom" };
    internal static readonly string[] MapPalettes = { "Standard", "High contrast" };
    internal static readonly string[] Grades = { "SS+", "SS", "S+", "S", "A", "B", "C", "D", "E" };
    internal static readonly float[] GradeAccuracy = { 0.95f, 0.90f, 0.85f, 0.80f, 0.70f, 0.60f, 0.50f, 0.20f, 0f };

    private static readonly (string Name, string Default, System.Func<OrbitConfig, string> Get, System.Action<OrbitConfig, string> Set)[] Colors =
    {
        ("Main time", "FFFFFF", c => c.TimerColor, (c, v) => c.TimerColor = v),
        ("Total duration", "9CAFC8", c => c.DurationColor, (c, v) => c.DurationColor = v),
        ("Progress percent", "55DAFF", c => c.PercentColor, (c, v) => c.PercentColor = v),
        ("Passed ring", "55DAFF", c => c.RingPassedColor, (c, v) => c.RingPassedColor = v),
        ("Remaining ring", "333B4B", c => c.RingFutureColor, (c, v) => c.RingFutureColor = v),
        ("Below personal best", "8A8F97", c => c.BelowBestColor, (c, v) => c.BelowBestColor = v),
        ("Passed graph", "2D2D2D", c => c.GraphPassedColor, (c, v) => c.GraphPassedColor = v),
        ("Position marker", "FFFFFF", c => c.PointerColor, (c, v) => c.PointerColor = v),
        ("Own death markers", "F5474E", c => c.OwnDeathColor, (c, v) => c.OwnDeathColor = v),
        ("Imported death markers", "FFDD4A", c => c.ImportedDeathColor, (c, v) => c.ImportedDeathColor = v),
        ("Custom spectrum start", "36B8E8", c => c.SpectrumStartColor, (c, v) => c.SpectrumStartColor = v),
        ("Custom spectrum end", "FFBE20", c => c.SpectrumEndColor, (c, v) => c.SpectrumEndColor = v),
        ("SS+", "8F48DB", c => c.SSPlusColor, (c, v) => c.SSPlusColor = v),
        ("SS", "59B0F4", c => c.SSColor, (c, v) => c.SSColor = v),
        ("S+", "F054B8", c => c.SPlusColor, (c, v) => c.SPlusColor = v),
        ("S", "F2D43D", c => c.SColor, (c, v) => c.SColor = v),
        ("A", "3CB371", c => c.AColor, (c, v) => c.AColor = v),
        ("B", "E58B3A", c => c.BColor, (c, v) => c.BColor = v),
        ("C", "C4C4C4", c => c.CColor, (c, v) => c.CColor = v),
        ("D", "707070", c => c.DColor, (c, v) => c.DColor = v),
        ("E", "FF0000", c => c.EColor, (c, v) => c.EColor = v),
    };

    private static Color32[]? _cached;
    internal static int ColorCount => Colors.Length;
    internal static string Name(OrbitColor slot) => Colors[(int)slot].Name;
    internal static Color32 Get(OrbitColor slot) => (_cached ??= ReadColors())[(int)slot];

    private static Color32[] ReadColors()
    {
        var settings = Plugin.Settings;
        var colors = new Color32[Colors.Length];
        for (var i = 0; i < colors.Length; i++)
        {
            var entry = Colors[i];
            if (!ColorUtility.TryParseHtmlString("#" + entry.Get(settings), out var color))
                ColorUtility.TryParseHtmlString("#" + entry.Default, out color);
            colors[i] = color;
        }
        return colors;
    }

    internal static void Set(OrbitColor slot, Color color)
    {
        var entry = Colors[(int)slot];
        var hex = ColorUtility.ToHtmlStringRGB(color);
        if (entry.Get(Plugin.Settings) == hex) return;
        entry.Set(Plugin.Settings, hex);
        if (_cached != null)
        {
            var opaque = (Color32)color;
            opaque.a = 255;
            _cached[(int)slot] = opaque;
        }
    }

    internal static void Reset()
    {
        foreach (var entry in Colors)
            entry.Set(Plugin.Settings, entry.Default);
        Plugin.Settings.SpectrumPalette = "Standard";
        Plugin.Settings.MapPalette = "Standard";
        _cached = null;
    }

    internal static bool IsAvailable(OrbitColor slot, GraphSources sources) => slot switch
    {
        OrbitColor.SpectrumStart or OrbitColor.SpectrumEnd => AudioReactiveMaterial.IsAvailable,
        OrbitColor.GraphPassed => sources.HasGraph,
        OrbitColor.OwnDeath or OrbitColor.ImportedDeath => sources.Insight.SupportsMapAnalysis,
        _ => true
    };

    internal static int Grade(float accuracy)
    {
        if (!float.IsFinite(accuracy) || accuracy < 0) return -1;
        for (var i = 0; i < Grades.Length; i++)
            if (accuracy >= GradeAccuracy[i]) return i;
        return -1;
    }

    internal static Color32 Resolve(string mode, Color32 fallback, int grade, bool belowBest)
    {
        if (belowBest && mode is ("Personal Best" or "Accuracy + PB")) return Get(OrbitColor.BelowBest);
        return grade >= 0 && mode is ("Accuracy" or "Accuracy + PB")
            ? Get((OrbitColor)((int)OrbitColor.SSPlus + grade)) : fallback;
    }

    internal static Color32 SpectrumColor(string palette, float frequency)
    {
        (Color32 start, Color32 end) = palette switch
        {
            "Ocean" => (new Color32(38, 88, 232, 255), new Color32(56, 240, 186, 255)),
            "Sunset" => (new Color32(239, 79, 119, 255), new Color32(255, 209, 104, 255)),
            "Mono" => (new Color32(194, 225, 246, 255), new Color32(194, 225, 246, 255)),
            "Custom" => (Get(OrbitColor.SpectrumStart), Get(OrbitColor.SpectrumEnd)),
            _ => (new Color32(54, 184, 232, 255), new Color32(255, 190, 32, 255))
        };
        return Color32.Lerp(start, end, frequency);
    }
}
