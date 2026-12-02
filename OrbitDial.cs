using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using HMUI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace BeatOrbit;

internal sealed class OrbitDial : Graphic
{
    internal const string RingBars = "Ring Bars";
    internal static readonly string[] GraphStyles = { "Bars", RingBars, "Line", "Area", "Filled" };
    private const double MeshUpdateInterval = 1.0 / 30;
    private static readonly Color32 AreaOutlinePassed = new(221, 221, 221, 255);
    // BeatInsight's density palette uses absolute values at 2.5 objects/s intervals.
    private static readonly Color32[] DensityColors =
    {
        new(128, 128, 128, 255),
        new(0, 255, 0, 255),
        new(255, 235, 4, 255),
        new(255, 128, 0, 255),
        new(255, 0, 0, 255),
        new(255, 0, 255, 255),
        new(128, 0, 128, 255)
    };
    private static readonly Color32[] ContrastDensityColors =
    {
        new(103, 116, 139, 255), new(51, 216, 242, 255), new(113, 245, 134, 255),
        new(255, 218, 68, 255), new(255, 135, 53, 255), new(245, 71, 133, 255), new(178, 113, 255, 255)
    };
    private AudioTimeSyncController _clock = null!;
    private TMP_Text _label = null!;
    private IReadOnlyList<float>? _density;
    private float? _densityDuration;
    private float _maximum;
    private float _progress = -1;
    private double _nextMeshUpdate;
    private int _second = -1;
    private int _duration = -1;
    private int _percent = -1;
    private bool _densityAligned;
    private string? _timerMode;
    private CurvedCanvasSettingsHelper? _previewCurvature;
    private float _previewRadius;
    private Material? _audioMaterial;
    private bool _liveSpectrum;
    private bool _previewSpectrum;
    private static readonly int OrbitCenterId = Shader.PropertyToID("_OrbitCenterWS");
    private Vector3? _audioCenter;
    private ScoreController? _score;
    private int _personalBest;
    private int _mapMaximum;
    private int _accuracyGrade = -1;
    private int _displayGrade = -2;
    private bool _displayBelowBest;
    private bool _appearanceDirty = true;
    private Color32 _passedRingColor;
    private Color32 _mainTextColor;
    private Color32 _percentTextColor;
    private string _durationHex = "";
    private string _percentHex = "";
    private string _textColorMode = "Static";
    private string _ringColorMode = "Personal Best";
    private bool _useBelowBestColor;
    private float _ringThickness = 0.55f;
    private readonly Color32[] _spectrumColors = new Color32[OrbitAppearance.SpectrumBars];
    private Color32[] _mapColors = DensityColors;
    private IReadOnlyList<OrbitDeathMarker> _deaths = Array.Empty<OrbitDeathMarker>();
    internal Task<OrbitAnalysis?>? Analysis { get; set; }
    internal bool HasAudioMaterial => _audioMaterial != null;

    internal void Initialize(AudioTimeSyncController clock, TMP_Text label, bool liveSpectrum)
    {
        _clock = clock;
        _audioMaterial = AudioReactiveMaterial.Create();
        _liveSpectrum = liveSpectrum && _audioMaterial != null;
        material = _audioMaterial ?? BeatSaberMarkupLanguage.Utilities.ImageResources.NoGlowMat;
        SetLabel(label);
    }

    internal void SetLabel(TMP_Text label)
    {
        _label = label;
        RefreshAppearance();
    }

    internal void RefreshAppearance()
    {
        var settings = Plugin.Settings;
        _label.fontSize = Mathf.Clamp(settings.TimerFontSize, 1.5f, 4.5f);
        _ringThickness = Mathf.Clamp(settings.RingThickness, 0.2f, 1.2f);
        _textColorMode = settings.TextColorMode;
        _ringColorMode = settings.RingColorMode;
        _useBelowBestColor = settings.GrayBelowPersonalBest;
        for (var i = 0; i < _spectrumColors.Length; i++)
            _spectrumColors[i] = OrbitAppearance.SpectrumColor(settings.SpectrumPalette, (float)i / (_spectrumColors.Length - 1));
        _mapColors = settings.MapPalette == "High contrast" ? ContrastDensityColors : DensityColors;
        _mainTextColor = OrbitAppearance.Get(OrbitColor.Timer);
        _percentTextColor = OrbitAppearance.Get(OrbitColor.Percent);
        _durationHex = ColorUtility.ToHtmlStringRGB(OrbitAppearance.Get(OrbitColor.Duration));
        _percentHex = ColorUtility.ToHtmlStringRGB(_percentTextColor);
        _appearanceDirty = true;
        _timerMode = null;
        if (_clock != null) Update();
    }

    internal void SetPreviewSpectrum(bool enabled) => _previewSpectrum = enabled;

    internal void ApplyAudioSettings()
    {
        if (_audioMaterial != null) AudioReactiveMaterial.ApplySettings(_audioMaterial);
    }

    internal void ResetGraph(bool liveSpectrum)
    {
        Analysis = null;
        _liveSpectrum = liveSpectrum && _audioMaterial != null;
        _density = null;
        _densityDuration = null;
        _maximum = 0;
        _deaths = Array.Empty<OrbitDeathMarker>();
        SetVerticesDirty();
    }

    protected override void OnDestroy()
    {
        if (_score != null) _score.scoreDidChangeEvent -= OnScoreChanged;
        if (_audioMaterial != null) Destroy(_audioMaterial);
        base.OnDestroy();
    }

    internal void TrackScore(ScoreController score)
    {
        _score = score;
        score.scoreDidChangeEvent += OnScoreChanged;
        OnScoreChanged(0, 0);
    }

    private void OnScoreChanged(int score, int modifiedScore)
    {
        if (_score == null) return;
        var possible = _score.immediateMaxPossibleMultipliedScore;
        _accuracyGrade = possible > 0 ? OrbitAppearance.Grade((float)_score.multipliedScore / possible) : -1;
    }

    internal void TrackPersonalBest(int personalBest, int mapMaximum)
    {
        _personalBest = personalBest;
        _mapMaximum = mapMaximum;
    }

    internal void UseCurvedPreview()
    {
        _previewCurvature = new CurvedCanvasSettingsHelper();
        material = BeatSaberMarkupLanguage.Utilities.ImageResources.NoGlowMat;
    }

    internal void SetDensity(IReadOnlyList<float> density, float duration, IReadOnlyList<OrbitDeathMarker>? deaths = null)
    {
        _density = density;
        _densityDuration = duration;
        _deaths = DeathMarkerClusters.Merge(deaths, density.Count);
        _maximum = 0;
        foreach (var value in density)
            _maximum = Mathf.Max(_maximum, value);
        SetVerticesDirty();
    }

    private void Update()
    {
        if (_clock == null) return;
        if (_audioMaterial != null)
        {
            var center = rectTransform.position;
            if (!_audioCenter.HasValue || !_audioCenter.Value.Equals(center))
            {
                _audioMaterial.SetVector(OrbitCenterId, center);
                _audioCenter = center;
            }
        }

        if (Analysis is { IsCompleted: true } analysis)
        {
            Analysis = null;
            var timeline = analysis.Result;
            if (timeline?.Duration is float duration)
                SetDensity(timeline.Values, duration, timeline.Deaths);
        }

        var playedMaximum = _score != null ? _score.immediateMaxPossibleMultipliedScore : 0;
        // The modified score is on the same scale as the saved personal best.
        var validScore = _score != null && !_score.invalidated;
        var belowBest = validScore && _personalBest > 0 && playedMaximum > 0 &&
                        Math.Round((double)_score!.modifiedScore * _mapMaximum / playedMaximum) < _personalBest;
        SetTime(_clock.songTime, _clock.songLength, belowBest, grade: validScore ? _accuracyGrade : -1);
    }

    internal void SetTime(float time, float length, bool belowPersonalBest = false, bool immediateMesh = false, int grade = -1)
    {
        var validClock = length > 0 && !float.IsInfinity(length) &&
                         !float.IsNaN(time) && !float.IsInfinity(time);
        time = validClock ? Mathf.Clamp(time, 0, length) : 0;
        var progress = validClock ? time / length : 0;
        var aligned = validClock && _densityDuration is float duration &&
                      Mathf.Abs(duration - length) <= 0.25f;

        var mode = Plugin.Settings.TimerMode;
        var percentOnly = mode == "Percent";
        var timeOnly = mode is "Elapsed only" or "Remaining only";
        var remaining = mode is "Remaining" or "Remaining only" or OrbitAppearance.RemainingWithoutPercent;
        var showPercent = !timeOnly && mode != OrbitAppearance.RemainingWithoutPercent;
        var second = Mathf.FloorToInt(remaining && validClock ? length - time : time);
        var total = validClock ? Mathf.FloorToInt(length) : 0;
        var percent = Mathf.FloorToInt(progress * 100);
        var modeChanged = mode != _timerMode;
        var shade = _useBelowBestColor && belowPersonalBest;
        var colorInputsChanged = _appearanceDirty || grade != _displayGrade || shade != _displayBelowBest;
        var ringChanged = false;
        if (colorInputsChanged || modeChanged)
        {
            var textColor = OrbitAppearance.Resolve(_textColorMode, percentOnly ? _percentTextColor : _mainTextColor, grade, shade);
            if (_label.color != (Color)textColor) _label.color = textColor;
            var ring = OrbitAppearance.Resolve(_ringColorMode, OrbitAppearance.Get(OrbitColor.RingPassed), grade, shade);
            ringChanged = (Color)ring != (Color)_passedRingColor || _appearanceDirty;
            _passedRingColor = ring;
            _displayGrade = grade;
            _displayBelowBest = shade;
            _appearanceDirty = false;
        }
        if (modeChanged || (showPercent && percent != _percent) ||
            (!percentOnly && (second != _second || (!timeOnly && total != _duration))))
        {
            _second = second;
            _duration = total;
            _percent = percent;
            _timerMode = mode;
            if (percentOnly)
                _label.SetText("{0}%", percent);
            else if (timeOnly)
                _label.text = $"{second / 60}:{second % 60:00}";
            else if (!showPercent)
                _label.text = $"−{second / 60}:{second % 60:00}\n<size=48%><color=#{_durationHex}>/ {total / 60}:{total % 60:00}</color></size>";
            else
                _label.text = $"{(remaining ? "−" : "")}{second / 60}:{second % 60:00}\n<size=48%><color=#{_durationHex}>/ {total / 60}:{total % 60:00}</color></size>\n<size=53%><color=#{_percentHex}>{percent}%</color></size>";
        }

        var stateChanged = aligned != _densityAligned || ringChanged;
        var progressChanged = progress != _progress;
        if (!immediateMesh && !stateChanged && !progressChanged) return;

        var now = Time.unscaledTimeAsDouble;
        if (!immediateMesh && !stateChanged && _progress >= 0 && progress > 0 && progress < 1 &&
            now < _nextMeshUpdate)
            return;

        _nextMeshUpdate = now + MeshUpdateInterval;
        _progress = progress;
        _densityAligned = aligned;
        SetVerticesDirty();
    }

    protected override void OnPopulateMesh(VertexHelper mesh)
    {
        mesh.Clear();
        _previewRadius = _previewCurvature?.GetCurvedCanvasSettings(canvas)?.radius ?? 0;
        var settings = Plugin.Settings;
        var radius = Mathf.Clamp(settings.Radius, 6f, 9.5f);
        var progress = Mathf.Clamp01(_progress);
        var passedRingColor = _passedRingColor;
        var futureColor = OrbitAppearance.Get(OrbitColor.RingFuture);
        var ringInner = radius - _ringThickness;
        var capRadius = _ringThickness * 0.5f;
        const int steps = 90;
        for (var i = 0; i < steps; i++)
        {
            var start = (float)i / steps;
            var end = (float)(i + 1) / steps;
            var split = Mathf.Clamp(progress, start, end);
            Arc(mesh, start, split, ringInner, radius, passedRingColor);
            Arc(mesh, split, end, ringInner, radius, futureColor);
        }

        if (progress > 0 && progress < 1)
        {
            Dot(mesh, Point(0, radius - capRadius), capRadius, passedRingColor);
            Dot(mesh, Point(progress, radius - capRadius), capRadius, passedRingColor);
        }

        var ringBars = settings.GraphStyle == RingBars;
        if (_liveSpectrum || _previewSpectrum)
        {
            const int bars = OrbitAppearance.SpectrumBars;
            for (var i = 0; i < bars; i++)
            {
                var frequency = (float)i / (bars - 1);
                var tint = WithOpacity(_spectrumColors[i], 1);
                var height = _previewSpectrum && _density is { Count: >= bars }
                    ? Mathf.Clamp01(_density[i] * settings.AudioIntensity / 100f)
                    : 1f;
                DrawDensityBand(mesh, (i + 0.16f) / bars, (i + 0.84f) / bars,
                    height, height, line: false, tint, tint, reactive: false, frequency,
                    liveSpectrum: _liveSpectrum, curvedSector: ringBars);
            }
        }
        else if (_densityAligned && _density is { } values && _maximum > 0)
        {
            var area = string.Equals(settings.GraphStyle, "Area", StringComparison.OrdinalIgnoreCase);
            var filled = string.Equals(settings.GraphStyle, "Filled", StringComparison.OrdinalIgnoreCase);
            if (area || filled || string.Equals(settings.GraphStyle, "Line", StringComparison.OrdinalIgnoreCase))
            {
                for (var i = 1; i < values.Count; i++)
                {
                    var start = (i - 0.5f) / values.Count;
                    var end = (i + 0.5f) / values.Count;
                    if (area || filled)
                        DrawDensity(mesh, progress, start, end, values[i - 1], values[i], line: false, opacity: area ? 0.28f : 0.8f);
                    if (!filled)
                        DrawDensity(mesh, progress, start, end, values[i - 1], values[i], line: true, lightPassed: area);
                }
            }
            else
            {
                var gap = ringBars ? Mathf.Clamp(values.Count / 720f, 0.13f, 0.28f) : 0.29f;
                for (var i = 0; i < values.Count; i++)
                {
                    if (values[i] <= 0) continue;
                    var start = (i + gap) / values.Count;
                    var end = (i + 1 - gap) / values.Count;
                    DrawDensity(mesh, progress, start, end, values[i], values[i], line: false,
                        frequencyAngle: (start + end) * 0.5f, curvedSector: ringBars);
                }
            }
        }

        if (_densityAligned && settings.ShowDeaths)
        {
            var size = 0.21f * Mathf.Clamp(settings.DeathMarkerSize, 100, 350) / 100f;
            for (var i = 0; i < _deaths.Count; i++)
            {
                var death = _deaths[i];
                var tint = OrbitAppearance.Get(death.Imported ? OrbitColor.ImportedDeath : OrbitColor.OwnDeath);
                var markerRadius = radius + Mathf.Max(0.25f, size + 0.04f);
                if (death.Imported && death.SharesSegment) markerRadius += 2 * size + 0.05f;
                var center = Point(death.Position, markerRadius);
                if (settings.DeathMarkerShape == "Crosses")
                    Cross(mesh, center, size, tint);
                else
                    Dot(mesh, center, size, tint);
            }
        }

        if (!settings.ShowPointer) return;
        var pointerColor = OrbitAppearance.Get(OrbitColor.Pointer);
        for (var dash = 0; dash < 7; dash++)
        {
            var dashRadius = radius + 0.2f + dash * 0.55f;
            Arc(mesh, progress - 0.0013f, progress + 0.0013f, dashRadius, dashRadius + 0.27f, pointerColor);
        }
        Dot(mesh, Point(progress, radius + 1.45f), 0.23f, pointerColor);
    }

    private void DrawDensity(VertexHelper mesh, float progress, float start, float end,
        float startDensity, float endDensity, bool line, float opacity = 1f, bool lightPassed = false,
        float? frequencyAngle = null, bool curvedSector = false)
    {
        var split = Mathf.Clamp(progress, start, end);
        var middle = Mathf.Lerp(startDensity, endDensity, (split - start) / (end - start));
        var shade = Plugin.Settings.ShadePassed;
        var passed = WithOpacity(lightPassed ? AreaOutlinePassed : OrbitAppearance.Get(OrbitColor.GraphPassed), opacity);
        DrawDensityBand(mesh, start, split, startDensity, middle, line,
            shade ? passed : DensityColor(startDensity, opacity),
            shade ? passed : DensityColor(middle, opacity), reactive: !shade, frequencyAngle, curvedSector: curvedSector);
        DrawDensityBand(mesh, split, end, middle, endDensity, line,
            DensityColor(middle, opacity), DensityColor(endDensity, opacity), reactive: true, frequencyAngle, curvedSector: curvedSector);
    }

    private void DrawDensityBand(VertexHelper mesh, float start, float end,
        float startDensity, float endDensity, bool line, Color32 startColor, Color32 endColor, bool reactive,
        float? frequencyAngle, bool liveSpectrum = false, bool curvedSector = false)
    {
        if (end <= start) return;
        var settings = Plugin.Settings;
        var radius = Mathf.Clamp(settings.Radius, 6f, 9.5f);
        var baseline = radius + (settings.Inward ? -_ringThickness - 0.5f : 0.6f);
        var height = Mathf.Clamp(settings.GraphHeight, 0.5f, 4f);
        var amplitude = settings.Inward ? -Mathf.Min(height, baseline - 3.5f) : height;
        var maximum = liveSpectrum || _previewSpectrum ? 1f : _maximum;
        var from = baseline + amplitude * Mathf.Clamp01(startDensity / maximum);
        var to = baseline + amplitude * Mathf.Clamp01(endDensity / maximum);
        var fromOther = line ? from - Mathf.Sign(amplitude) * 0.16f : baseline;
        var toOther = line ? to - Mathf.Sign(amplitude) * 0.16f : baseline;

        var resolution = curvedSector
            ? Mathf.Max(2, Mathf.CeilToInt((end - start) * 360))
            : Mathf.Max(1, Mathf.CeilToInt((end - start) * 90));
        var index = mesh.currentVertCount;
        for (var step = 0; step <= resolution; step++)
        {
            var fraction = (float)step / resolution;
            var angle = Mathf.Lerp(start, end, fraction);
            var edge = Mathf.Lerp(from, to, fraction);
            var other = Mathf.Lerp(fromOther, toOther, fraction);
            var color = Color32.Lerp(startColor, endColor, fraction);
            var inner = Mathf.Min(edge, other);
            var outer = Mathf.Max(edge, other);
            var frequency = frequencyAngle ?? angle;
            var spectrum = liveSpectrum ? 7f + frequency : (reactive ? 1f : -1f) * (1f + frequency);
            AddVertex(mesh, Point(angle, inner), color, spectrum, ((line ? edge : inner) - baseline) / inner);
            AddVertex(mesh, Point(angle, outer), color, spectrum, ((line ? edge : outer) - baseline) / outer);
            if (step == 0) continue;
            var previous = index + (step - 1) * 2;
            mesh.AddTriangle(previous, previous + 1, previous + 3);
            mesh.AddTriangle(previous + 3, previous + 2, previous);
        }
    }

    private Color32 DensityColor(float density, float opacity)
    {
        var limit = Plugin.Settings.HighlightPeaks ? _mapColors.Length - 1 : 3;
        var position = Mathf.Clamp(density / 2.5f, 0, limit);
        var lower = Mathf.Min(Mathf.FloorToInt(position), _mapColors.Length - 2);
        return WithOpacity(Color32.Lerp(_mapColors[lower], _mapColors[lower + 1], position - lower), opacity);
    }

    private static Color32 WithOpacity(Color32 color, float opacity)
    {
        color.a = (byte)Mathf.RoundToInt(255 * Mathf.Clamp01(Plugin.Settings.GraphOpacity) * opacity);
        return color;
    }

    private void AddVertex(VertexHelper mesh, Vector2 point, Color32 tint, float spectrum = 0f, float radialFraction = 0f)
    {
        var vertex = UIVertex.simpleVert;
        vertex.position = point;
        vertex.color = tint;
        vertex.uv0 = _audioMaterial == null
            ? new Vector2(0.5f, 0.5f)
            : new Vector2(spectrum, radialFraction);
        vertex.uv2 = new Vector2(_previewRadius, 0);
        mesh.AddVert(vertex);
    }

    private void Cross(VertexHelper mesh, Vector2 center, float extent, Color32 tint)
    {
        var diagonal = new Vector2(extent * 0.8f, extent * 0.8f);
        Stroke(diagonal);
        Stroke(new Vector2(-diagonal.x, diagonal.y));

        void Stroke(Vector2 axis)
        {
            var edge = new Vector2(-axis.y, axis.x) * 0.25f;
            var index = mesh.currentVertCount;
            AddVertex(mesh, center - axis - edge, tint);
            AddVertex(mesh, center - axis + edge, tint);
            AddVertex(mesh, center + axis + edge, tint);
            AddVertex(mesh, center + axis - edge, tint);
            mesh.AddTriangle(index, index + 1, index + 2);
            mesh.AddTriangle(index + 2, index + 3, index);
        }
    }

    private void Dot(VertexHelper mesh, Vector2 center, float radius, Color32 tint)
    {
        const int sides = 12;
        var index = mesh.currentVertCount;
        AddVertex(mesh, center, tint);
        for (var side = 0; side < sides; side++)
        {
            AddVertex(mesh, center + Point((float)side / sides, radius), tint);
            mesh.AddTriangle(index, index + 1 + side, index + 1 + (side + 1) % sides);
        }
    }

    private void Arc(VertexHelper mesh, float start, float end,
        float inner, float outer, Color32 tint)
    {
        if (end <= start) return;
        var index = mesh.currentVertCount;
        AddVertex(mesh, Point(start, inner), tint);
        AddVertex(mesh, Point(start, outer), tint);
        AddVertex(mesh, Point(end, outer), tint);
        AddVertex(mesh, Point(end, inner), tint);
        mesh.AddTriangle(index, index + 1, index + 2);
        mesh.AddTriangle(index + 2, index + 3, index);
    }

    private static Vector2 Point(float fraction, float radius)
    {
        var angle = fraction * 2 * Mathf.PI;
        return new Vector2(Mathf.Sin(angle), Mathf.Cos(angle)) * radius;
    }
}
