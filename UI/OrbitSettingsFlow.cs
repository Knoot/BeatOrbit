using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Xml.Linq;
using BeatSaberMarkupLanguage;
using BeatSaberMarkupLanguage.Attributes;
using BeatSaberMarkupLanguage.Components.Settings;
using BeatSaberMarkupLanguage.ViewControllers;
using HMUI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace BeatOrbit;

public sealed class OrbitSettingsFlow : FlowCoordinator
{
    private static OrbitSettingsFlow? _instance;
    private FlowCoordinator? _parent;

    internal static void Open()
    {
        if (_instance == null)
            _instance = BeatSaberUI.CreateFlowCoordinator<OrbitSettingsFlow>();

        var parent = BeatSaberUI.MainFlowCoordinator.YoungestChildFlowCoordinatorOrSelf();
        if (parent == _instance) return;
        _instance._parent = parent;
        parent.PresentFlowCoordinator(_instance);
    }

    protected override void DidActivate(bool firstActivation, bool addedToHierarchy, bool screenSystemEnabling)
    {
        if (!firstActivation) return;
        var version = typeof(Plugin).Assembly
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion.Split('+')[0];
        SetTitle(string.IsNullOrEmpty(version) ? "BeatOrbit" : $"BeatOrbit v{version}");
        showBackButton = true;
        var settings = BeatSaberUI.CreateViewController<OrbitSettingsView>();
        var preview = BeatSaberUI.CreateViewController<OrbitPreviewView>();
        settings.Preview = preview;
        ProvideInitialViewControllers(settings, rightScreenViewController: preview);
    }

    protected override void BackButtonWasPressed(ViewController topViewController) =>
        _parent?.DismissFlowCoordinator(this);
}

public abstract class OrbitLocalizedView : BSMLResourceViewController
{
    private readonly Dictionary<TMP_Text, string> _labels = new();

    protected override void DidActivate(bool firstActivation, bool addedToHierarchy, bool screenSystemEnabling)
    {
        OrbitLocalization.Initialize();
        base.DidActivate(firstActivation, addedToHierarchy, screenSystemEnabling);
        if (firstActivation) OrbitLocalization.Changed += Localize;
        Localize();
    }

    private void Localize()
    {
        OrbitLocalization.UpdateLabels(this, _labels);
        foreach (var setting in GetComponentsInChildren<ListSetting>(true))
        {
            foreach (var label in setting.GetComponentsInChildren<TMP_Text>(true))
                OrbitLocalization.FitLabel(label);
            setting.ReceiveValue();
        }
    }

    protected override void OnDestroy()
    {
        OrbitLocalization.Changed -= Localize;
        base.OnDestroy();
    }
}

public sealed class OrbitSettingsView : OrbitLocalizedView
{
    private static readonly FieldInfo? SliderHandleGraphic =
        typeof(TextSlider).GetField("_handleGraphic", BindingFlags.Instance | BindingFlags.NonPublic);
    private GraphSources? _sources;
    private GraphSources Sources => _sources ??= GraphSources.Shared;
    private OrbitColor _colorTarget;
    private string _previewGrade = "No score";

    public override string ResourceName => "BeatOrbit.UI.OrbitSettings.bsml";
    public override string Content
    {
        get
        {
            var source = Sources;
            var layout = XDocument.Parse(base.Content);
            layout.Descendants().Where(element => (string?)element.Attribute("id") switch
            {
                "graph-tab" => !source.HasGraph && !AudioReactiveMaterial.IsAvailable,
                "map-graph-source" or "map-graph-shade" or "map-graph-peaks" => !source.HasGraph,
                "graph-appearance" => !source.HasGraph && !AudioReactiveMaterial.IsAvailable,
                "death-markers" => !source.Insight.SupportsMapAnalysis,
                "graph-segments" => !source.HasSegmentCount,
                "audio-reactivity" or "audio-intensity" => !AudioReactiveMaterial.IsAvailable,
                "map-palette" => !source.HasGraph,
                "spectrum-palette" => !AudioReactiveMaterial.IsAvailable,
                _ => false
            }).Remove();
            return layout.ToString(SaveOptions.DisableFormatting);
        }
    }
    internal OrbitPreviewView Preview { get; set; } = null!;

    [UIValue("Styles")] private readonly object[] Styles = OrbitDial.GraphStyles;
    [UIValue("Timers")] private object[] Timers => OrbitAppearance.TimerModes;
    [UIValue("ColorModes")] private object[] ColorModes => OrbitAppearance.ColorModes;
    [UIValue("SpectrumPalettes")] private object[] SpectrumPalettes => OrbitAppearance.SpectrumPalettes;
    [UIValue("MapPalettes")] private object[] MapPalettes => OrbitAppearance.MapPalettes;
    [UIValue("PreviewGrades")] private readonly object[] PreviewGrades = new object[] { "No score" }.Concat(OrbitAppearance.Grades).ToArray();
    [UIValue("ColorTargets")] private object[] ColorTargets => Enumerable.Range(0, OrbitAppearance.ColorCount)
        .Select(index => (OrbitColor)index).Where(color => OrbitAppearance.IsAvailable(color, Sources))
        .Select(color => (object)OrbitAppearance.Name(color)).ToArray();
    [UIValue("Metrics")] private object[] Metrics => Sources.Options;
    [UIValue("ResolutionModes")] private readonly object[] ResolutionModes = { "Manual", "Auto" };
    [UIComponent("resolution-mode")] private ListSetting? _resolutionMode = null;
    [UIComponent("manual-segments")] private SliderSetting? _manualSegments = null;
    [UIValue("MarkerShapes")] private readonly object[] MarkerShapes = { "Dots", "Crosses" };

    [UIAction("format-localized-choice")]
    private string FormatChoice(string value) => OrbitLocalization.Choice(value);

    [UIAction("#post-parse")]
    private void ConfigureSettingsLayout()
    {
        CompactSliderHandles(this);
        RefreshResolutionControls();
    }

    private void RefreshResolutionControls()
    {
        var available = Sources.SupportsResolution(Sources.Selected);
        if (_resolutionMode != null) _resolutionMode.gameObject.SetActive(available);
        if (_manualSegments != null) _manualSegments.gameObject.SetActive(available && ResolutionMode == "Manual");
    }

    internal static void CompactSliderHandles(Component view)
    {
        foreach (var setting in view.GetComponentsInChildren<SliderSetting>(true))
        {
            if (SliderHandleGraphic?.GetValue(setting.Slider) is not Graphic handle) continue;
            var scale = handle.rectTransform.localScale;
            scale.y *= 0.52f;
            handle.rectTransform.localScale = scale;
        }
    }

    [UIValue("GraphMetric")]
    public string GraphMetric
    {
        get => Sources.Selected;
        set { Plugin.Settings.GraphMetric = value; RefreshResolutionControls(); Preview.Refresh(); }
    }

    [UIValue("AudioReactiveGraph")]
    public bool AudioReactiveGraph
    {
        get => Plugin.Settings.AudioReactiveGraph;
        set { Plugin.Settings.AudioReactiveGraph = value; Preview.Refresh(); }
    }

    [UIValue("AudioIntensity")]
    public int AudioIntensity
    {
        get => Mathf.Clamp(Plugin.Settings.AudioIntensity, 0, 200);
        set { Plugin.Settings.AudioIntensity = value; Preview.Refresh(); }
    }

    [UIAction("format-audio-intensity")]
    private string FormatAudioIntensity(int value) => $"{value}%";

    [UIValue("InGameSettingsEnabled")]
    public bool InGameSettingsEnabled
    {
        get => Plugin.Settings.InGameSettingsEnabled;
        set => Plugin.Settings.InGameSettingsEnabled = value;
    }

    [UIValue("ShowDeaths")]
    public bool ShowDeaths
    {
        get => Plugin.Settings.ShowDeaths;
        set { Plugin.Settings.ShowDeaths = value; Preview.Refresh(); }
    }

    [UIValue("DeathMarkerShape")]
    public string DeathMarkerShape
    {
        get => Plugin.Settings.DeathMarkerShape == "Crosses" ? "Crosses" : "Dots";
        set { Plugin.Settings.DeathMarkerShape = value; Preview.Refresh(); }
    }

    [UIValue("DeathMarkerSize")]
    public int DeathMarkerSize
    {
        get => Mathf.Clamp(Plugin.Settings.DeathMarkerSize, 100, 350);
        set { Plugin.Settings.DeathMarkerSize = value; Preview.Refresh(); }
    }

    [UIAction("format-marker-size")]
    private string FormatMarkerSize(int size) => $"{size}%";

    [UIValue("GraphStyle")]
    public string GraphStyle
    {
        get => Array.IndexOf(Styles, Plugin.Settings.GraphStyle) >= 0 ? Plugin.Settings.GraphStyle : "Bars";
        set { Plugin.Settings.GraphStyle = value; Preview.Refresh(); }
    }

    [UIValue("Inward")]
    public bool Inward
    {
        get => Plugin.Settings.Inward;
        set { Plugin.Settings.Inward = value; Preview.Refresh(); }
    }

    [UIValue("TimerMode")]
    public string TimerMode
    {
        get => Array.IndexOf(Timers, Plugin.Settings.TimerMode) >= 0 ? Plugin.Settings.TimerMode : "Elapsed";
        set { Plugin.Settings.TimerMode = value; Preview.Refresh(); }
    }

    [UIValue("TimerFontSize")]
    public float TimerFontSize
    {
        get => Mathf.Clamp(Plugin.Settings.TimerFontSize, 1.5f, 4.5f);
        set { Plugin.Settings.TimerFontSize = value; Preview.Refresh(); }
    }

    [UIValue("RingThickness")]
    public float RingThickness
    {
        get => Mathf.Clamp(Plugin.Settings.RingThickness, 0.2f, 1.2f);
        set { Plugin.Settings.RingThickness = value; Preview.Refresh(); }
    }

    [UIValue("TextColorMode")]
    public string TextColorMode
    {
        get => ValidChoice(Plugin.Settings.TextColorMode, OrbitAppearance.ColorModes, "Static");
        set { Plugin.Settings.TextColorMode = value; Preview.Refresh(); }
    }

    [UIValue("RingColorMode")]
    public string RingColorMode
    {
        get => ValidChoice(Plugin.Settings.RingColorMode, OrbitAppearance.ColorModes, "Personal Best");
        set { Plugin.Settings.RingColorMode = value; Preview.Refresh(); }
    }

    [UIValue("PreviewGrade")]
    public string PreviewGrade
    {
        get => _previewGrade;
        set
        {
            _previewGrade = value;
            Preview.Grade = Array.IndexOf(OrbitAppearance.Grades, value);
            Preview.Refresh();
        }
    }

    [UIValue("MapPalette")]
    public string MapPalette
    {
        get => ValidChoice(Plugin.Settings.MapPalette, OrbitAppearance.MapPalettes, "Standard");
        set { Plugin.Settings.MapPalette = value; Preview.Refresh(); }
    }

    [UIValue("SpectrumPalette")]
    public string SpectrumPalette
    {
        get => ValidChoice(Plugin.Settings.SpectrumPalette, OrbitAppearance.SpectrumPalettes, "Standard");
        set { Plugin.Settings.SpectrumPalette = value; Preview.Refresh(); }
    }

    [UIValue("ColorTarget")]
    public string ColorTarget
    {
        get => OrbitAppearance.Name(_colorTarget);
        set
        {
            for (var i = 0; i < OrbitAppearance.ColorCount; i++)
            {
                var color = (OrbitColor)i;
                if (OrbitAppearance.Name(color) != value) continue;
                _colorTarget = color;
                NotifyPropertyChanged(nameof(EditingColor));
                break;
            }
        }
    }

    [UIValue("EditingColor")]
    public Color EditingColor
    {
        get => OrbitAppearance.Get(_colorTarget);
        set { OrbitAppearance.Set(_colorTarget, value); Preview.Refresh(); }
    }

    [UIAction("preview-color")]
    private void PreviewColor(Color value) => EditingColor = value;

    [UIAction("reset-colors")]
    private void ResetColors()
    {
        OrbitAppearance.Reset();
        NotifyPropertyChanged(nameof(EditingColor));
        NotifyPropertyChanged(nameof(MapPalette));
        NotifyPropertyChanged(nameof(SpectrumPalette));
        Preview.Refresh();
    }

    private static string ValidChoice(string value, string[] choices, string fallback) =>
        Array.IndexOf(choices, value) >= 0 ? value : fallback;

    [UIValue("Radius")]
    public float Radius
    {
        get => Plugin.Settings.Radius;
        set { Plugin.Settings.Radius = value; Preview.Refresh(); }
    }

    [UIValue("GraphHeight")]
    public float GraphHeight
    {
        get => Plugin.Settings.GraphHeight;
        set { Plugin.Settings.GraphHeight = value; Preview.Refresh(); }
    }

    [UIValue("GraphOpacity")]
    public float GraphOpacity
    {
        get => Plugin.Settings.GraphOpacity;
        set { Plugin.Settings.GraphOpacity = value; Preview.Refresh(); }
    }

    [UIValue("ResolutionMode")]
    public string ResolutionMode
    {
        get => Plugin.Settings.GraphResolutionMode == "Auto" ? "Auto" : "Manual";
        set { Plugin.Settings.GraphResolutionMode = value; RefreshResolutionControls(); Preview.Refresh(); }
    }

    [UIValue("GraphSegments")]
    public int GraphSegments
    {
        get => Mathf.Clamp(Plugin.Settings.GraphSegments, 30, 360);
        set { Plugin.Settings.GraphSegments = value; Preview.Refresh(); }
    }

    [UIValue("ShadePassed")]
    public bool ShadePassed
    {
        get => Plugin.Settings.ShadePassed;
        set { Plugin.Settings.ShadePassed = value; Preview.Refresh(); }
    }

    [UIValue("HighlightPeaks")]
    public bool HighlightPeaks
    {
        get => Plugin.Settings.HighlightPeaks;
        set { Plugin.Settings.HighlightPeaks = value; Preview.Refresh(); }
    }

    [UIValue("ShowPointer")]
    public bool ShowPointer
    {
        get => Plugin.Settings.ShowPointer;
        set { Plugin.Settings.ShowPointer = value; Preview.Refresh(); }
    }

    [UIValue("GrayBelowPersonalBest")]
    public bool GrayBelowPersonalBest
    {
        get => Plugin.Settings.GrayBelowPersonalBest;
        set { Plugin.Settings.GrayBelowPersonalBest = value; Preview.Refresh(); }
    }
}

public sealed class OrbitPreviewView : OrbitLocalizedView
{
    private const int Duration = 240;
    private const int PresetScale = 90;
    private OrbitDial? _dial;
    private Func<float, float>? _preset;
    private GraphSources? _source;
    private int _previewSegments;
    private string? _previewMetric;
    private bool _previewSpectrum;
    private bool _previewAdaptive;
    internal int Grade { get; set; } = -1;
    private static readonly OrbitDeathMarker[] PreviewDeaths =
    {
        new(0.35f, false), new(0.68f, true), new(0.79f, false)
    };
    private int _time = 24;

    public override string ResourceName => "BeatOrbit.UI.OrbitPreview.bsml";

    [UIComponent("dial-host")] private RectTransform _host = null!;
    [UIComponent("density-presets")] private RectTransform _densityPresets = null!;

    [UIValue("preview-time")]
    public int PreviewTime
    {
        get => _time;
        set { _time = value; Refresh(); }
    }

    [UIAction("format-time")]
    private string FormatTime(int seconds) => $"{seconds / 60}:{seconds % 60:00}";

    [UIAction("#post-parse")]
    private void CreatePreview()
    {
        OrbitSettingsView.CompactSliderHandles(this);
        var rootObject = new GameObject("Preview overlay", typeof(RectTransform), typeof(LayoutElement));
        rootObject.layer = _host.gameObject.layer;
        rootObject.GetComponent<LayoutElement>().ignoreLayout = true;
        var root = (RectTransform)rootObject.transform;
        root.SetParent(_host, false);
        root.sizeDelta = new Vector2(29, 29);
        root.localScale = Vector3.one * 1.4f;

        var dialObject = new GameObject("Preview dial", typeof(RectTransform));
        dialObject.layer = rootObject.layer;
        dialObject.transform.SetParent(root, false);
        _dial = dialObject.AddComponent<OrbitDial>();
        _dial.rectTransform.sizeDelta = root.sizeDelta;
        _dial.raycastTarget = false;
        _dial.UseCurvedPreview();

#if BEATORBIT_GAME_1_40_8
        var label = BeatSaberUI.CreateText(root, "", Vector2.zero, new Vector2(24, 15));
#else
        var center = Vector2.one * 0.5f;
        var label = BeatSaberUI.CreateCurvedUIText(root, "", center, center, Vector2.zero, new Vector2(24, 15));
#endif
        label.fontSize = 3;
        label.alignment = TextAlignmentOptions.Center;
        label.raycastTarget = false;
        _dial.SetLabel(label);
        _source = GraphSources.Shared;
        Steady();
    }

    internal void Refresh()
    {
        if (_dial == null || _source == null) return;
        var metric = _source.Selected;
        var spectrum = metric == GraphSources.None && Plugin.Settings.AudioReactiveGraph &&
                       Plugin.Settings.AudioIntensity > 0 && AudioReactiveMaterial.IsAvailable;
        var adaptive = _source.UsesAuto(metric);
        var segments = spectrum ? OrbitAppearance.SpectrumBars : _source.SegmentsFor(metric);
        _densityPresets.gameObject.SetActive(metric != GraphSources.None || spectrum);
        if (_preset != null && (metric != _previewMetric || segments != _previewSegments ||
                                spectrum != _previewSpectrum || adaptive != _previewAdaptive))
        {
            var values = metric == GraphSources.None && !spectrum ? Array.Empty<float>() : new float[segments];
            var activity = adaptive && metric == GraphSources.AverageSps ? new float[segments] : values;
            for (var i = 0; i < values.Length; i++)
            {
                var coordinate = (i + 0.5f) * PresetScale / segments - 0.5f;
                var sample = _preset(coordinate);
                activity[i] = sample;
                values[i] = spectrum ? Mathf.Clamp01(sample / 14f) : metric switch
                {
                    GraphSources.AverageSps => sample * 0.65f,
                    GraphSources.Pass => sample * sample * 0.08f,
                    GraphSources.Tech => sample * (0.35f + 0.18f * Mathf.Sin(coordinate * 0.46f)),
                    _ => sample
                };
            }
            if (adaptive) values = GraphResolution.Adapt(values, activity, metric, Duration);
            _dial.SetDensity(values, Duration, _source.Insight.SupportsMapAnalysis ? PreviewDeaths : null);
            _dial.SetPreviewSpectrum(spectrum);
            _previewSpectrum = spectrum;
            _previewMetric = metric;
            _previewSegments = segments;
            _previewAdaptive = adaptive;
        }
        _dial.RefreshAppearance();
        _dial.SetTime(_time, Duration, belowPersonalBest: _time >= 20 && _time < 120, immediateMesh: true, grade: Grade);
    }

    [UIAction("steady")]
    private void Steady() => SetPreset(i => 4.6f + 0.9f * Mathf.Sin(i * 0.38f) + 0.5f * Mathf.Sin(i * 1.7f));

    [UIAction("bursts")]
    private void Bursts() => SetPreset(i =>
        1.5f + 11f * Mathf.Pow(Mathf.Max(0, Mathf.Sin(i * 0.25f)), 3f) + 0.65f * Mathf.Sin(i * 2.1f));

    [UIAction("build-up")]
    private void BuildUp() => SetPreset(i =>
        1.2f + 13f * i / (PresetScale - 1) + 0.8f * Mathf.Sin(i * 0.9f));

    private void SetPreset(Func<float, float> sample)
    {
        if (_dial == null) return;
        _preset = sample;
        _previewMetric = null;
        Refresh();
    }
}
