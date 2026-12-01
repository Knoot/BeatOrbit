using System;
using System.Reflection;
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
        SetTitle("BeatOrbit");
        showBackButton = true;
        var settings = BeatSaberUI.CreateViewController<OrbitSettingsView>();
        var preview = BeatSaberUI.CreateViewController<OrbitPreviewView>();
        settings.Preview = preview;
        ProvideInitialViewControllers(settings, rightScreenViewController: preview);
    }

    protected override void BackButtonWasPressed(ViewController topViewController) =>
        _parent?.DismissFlowCoordinator(this);
}

public sealed class OrbitSettingsView : BSMLResourceViewController
{
    private static readonly FieldInfo? SliderHandleGraphic =
        typeof(TextSlider).GetField("_handleGraphic", BindingFlags.Instance | BindingFlags.NonPublic);

    public override string ResourceName => "BeatOrbit.UI.OrbitSettings.bsml";
    internal OrbitPreviewView Preview { get; set; } = null!;

    [UIValue("Styles")] private readonly object[] Styles = { "Bars", "Line", "Area", "Filled" };
    [UIValue("Timers")] private readonly object[] Timers = { "Elapsed", "Remaining", "Percent" };
    [UIValue("Metrics")] private readonly object[] Metrics = { "Density", "Average SPS" };
    [UIValue("MarkerShapes")] private readonly object[] MarkerShapes = { "Dots", "Crosses" };
    [UIComponent("graph-metric")] private RectTransform _graphMetric = null!;
    [UIComponent("death-markers")] private RectTransform _deathMarkers = null!;

    [UIAction("#post-parse")]
    private void ConfigureSettingsLayout()
    {
        var available = new BeatInsightSource().SupportsMapAnalysis;
        _graphMetric.gameObject.SetActive(available);
        _deathMarkers.gameObject.SetActive(available);

        foreach (var setting in GetComponentsInChildren<SliderSetting>(true))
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
        get => Plugin.Settings.GraphMetric == "Average SPS" ? "Average SPS" : "Density";
        set { Plugin.Settings.GraphMetric = value; Preview.Refresh(); }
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

    [UIValue("Resolution")]
    public int Resolution
    {
        get => Plugin.Settings.Resolution;
        set { Plugin.Settings.Resolution = value; Preview.Refresh(); }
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

public sealed class OrbitPreviewView : BSMLResourceViewController
{
    private const int Duration = 240;
    private const int SegmentCount = 90;
    private OrbitDial? _dial;
    private float[]? _preset;
    private bool _supportsMapAnalysis;
    private bool? _previewSps;
    private static readonly OrbitDeathMarker[] PreviewDeaths =
    {
        new(0.35f, false), new(0.68f, true), new(0.79f, false)
    };
    private int _time = 24;

    public override string ResourceName => "BeatOrbit.UI.OrbitPreview.bsml";

    [UIComponent("dial-host")] private RectTransform _host = null!;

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

        var center = Vector2.one * 0.5f;
        var label = BeatSaberUI.CreateCurvedUIText(root, "", center, center, Vector2.zero, new Vector2(24, 15));
        label.fontSize = 3;
        label.alignment = TextAlignmentOptions.Center;
        label.raycastTarget = false;
        _dial.SetLabel(label);
        _supportsMapAnalysis = new BeatInsightSource().SupportsMapAnalysis;
        Steady();
    }

    internal void Refresh()
    {
        if (_dial == null) return;
        var sps = _supportsMapAnalysis && Plugin.Settings.GraphMetric == "Average SPS";
        if (_preset != null && sps != _previewSps)
        {
            var values = sps ? Array.ConvertAll(_preset, value => value * 0.65f) : _preset;
            _dial.SetDensity(values, Duration, _supportsMapAnalysis ? PreviewDeaths : null);
            _previewSps = sps;
        }
        _dial.SetTime(_time, Duration, belowPersonalBest: _time >= 20 && _time < 120);
        _dial.SetVerticesDirty();
    }

    [UIAction("steady")]
    private void Steady() => SetPreset(i => 4.6f + 0.9f * Mathf.Sin(i * 0.38f) + 0.5f * Mathf.Sin(i * 1.7f));

    [UIAction("bursts")]
    private void Bursts() => SetPreset(i =>
        1.5f + 11f * Mathf.Pow(Mathf.Max(0, Mathf.Sin(i * 0.25f)), 3f) + 0.65f * Mathf.Sin(i * 2.1f));

    [UIAction("build-up")]
    private void BuildUp() => SetPreset(i =>
        1.2f + 13f * i / (SegmentCount - 1) + 0.8f * Mathf.Sin(i * 0.9f));

    private void SetPreset(Func<int, float> sample)
    {
        if (_dial == null) return;
        var values = new float[SegmentCount];
        for (var i = 0; i < values.Length; i++)
            values[i] = sample(i);
        _preset = values;
        _previewSps = null;
        Refresh();
    }
}
