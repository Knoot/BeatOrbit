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
    private const double MeshUpdateInterval = 1.0 / 30;
    private static readonly Color32 RingPassed = new(85, 218, 255, 255);
    private static readonly Color32 RingBelowPersonalBest = new(138, 143, 151, 255);
    private static readonly Color32 RingFuture = new(51, 59, 75, 255);
    private static readonly Color32 GraphPassed = new(45, 45, 45, 255);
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
    private static readonly int OrbitCenterId = Shader.PropertyToID("_OrbitCenterWS");
    private Vector3? _audioCenter;
    private ScoreController? _score;
    private int _personalBest;
    private int _mapMaximum;
    private bool _belowPersonalBest;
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
        Update();
    }

    internal void SetLabel(TMP_Text label) => _label = label;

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
        if (_audioMaterial != null) Destroy(_audioMaterial);
        base.OnDestroy();
    }

    internal void TrackPersonalBest(ScoreController score, int personalBest, int mapMaximum)
    {
        _score = score;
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
        var belowBest = _score != null && !_score.invalidated && playedMaximum > 0 &&
                        Math.Round((double)_score.modifiedScore * _mapMaximum / playedMaximum) < _personalBest;
        SetTime(_clock.songTime, _clock.songLength, belowBest);
    }

    internal void SetTime(float time, float length, bool belowPersonalBest = false, bool immediateMesh = false)
    {
        var validClock = length > 0 && !float.IsInfinity(length) &&
                         !float.IsNaN(time) && !float.IsInfinity(time);
        time = validClock ? Mathf.Clamp(time, 0, length) : 0;
        var progress = validClock ? time / length : 0;
        var aligned = validClock && _densityDuration is float duration &&
                      Mathf.Abs(duration - length) <= 0.25f;

        var mode = Plugin.Settings.TimerMode;
        var percentOnly = mode == "Percent";
        var second = Mathf.FloorToInt(mode == "Remaining" && validClock ? length - time : time);
        var total = validClock ? Mathf.FloorToInt(length) : 0;
        var percent = Mathf.FloorToInt(progress * 100);
        if (mode != _timerMode || percent != _percent ||
            (!percentOnly && (second != _second || total != _duration)))
        {
            _second = second;
            _duration = total;
            _percent = percent;
            _timerMode = mode;
            if (percentOnly)
                _label.SetText("<color=#55DAFF>{0}%</color>", percent);
            else
                _label.text = $"{(mode == "Remaining" ? "−" : "")}{second / 60}:{second % 60:00}\n<size=48%><color=#9CAFC8>/ {total / 60}:{total % 60:00}</color></size>\n<size=53%><color=#55DAFF>{percent}%</color></size>";
        }

        var shadeRing = Plugin.Settings.GrayBelowPersonalBest && belowPersonalBest;
        var stateChanged = aligned != _densityAligned || shadeRing != _belowPersonalBest;
        var progressChanged = progress != _progress;
        if (!immediateMesh && !stateChanged && !progressChanged) return;

        var now = Time.unscaledTimeAsDouble;
        if (!immediateMesh && !stateChanged && _progress >= 0 && progress > 0 && progress < 1 &&
            now < _nextMeshUpdate)
            return;

        _nextMeshUpdate = now + MeshUpdateInterval;
        _progress = progress;
        _densityAligned = aligned;
        _belowPersonalBest = shadeRing;
        SetVerticesDirty();
    }

    protected override void OnPopulateMesh(VertexHelper mesh)
    {
        mesh.Clear();
        _previewRadius = _previewCurvature?.GetCurvedCanvasSettings(canvas)?.radius ?? 0;
        var settings = Plugin.Settings;
        var radius = Mathf.Clamp(settings.Radius, 6f, 9.5f);
        var progress = Mathf.Clamp01(_progress);
        var passedRingColor = _belowPersonalBest ? RingBelowPersonalBest : RingPassed;
        const int steps = 90;
        for (var i = 0; i < steps; i++)
        {
            var start = (float)i / steps;
            var end = (float)(i + 1) / steps;
            var split = Mathf.Clamp(progress, start, end);
            Arc(mesh, start, split, radius - 0.55f, radius, passedRingColor);
            Arc(mesh, split, end, radius - 0.55f, radius, RingFuture);
        }

        if (progress > 0 && progress < 1)
        {
            Dot(mesh, Point(0, radius - 0.275f), 0.275f, passedRingColor);
            Dot(mesh, Point(progress, radius - 0.275f), 0.275f, passedRingColor);
        }

        if (_liveSpectrum)
        {
            const int bars = 48;
            for (var i = 0; i < bars; i++)
            {
                var frequency = (float)i / (bars - 1);
                var tint = WithOpacity(Color32.Lerp(new Color32(54, 184, 232, 255),
                    new Color32(255, 190, 32, 255), frequency), 1);
                DrawDensityBand(mesh, (i + 0.16f) / bars, (i + 0.84f) / bars,
                    1, 1, line: false, tint, tint, reactive: false, frequency, liveSpectrum: true);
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
                const float gap = 0.29f;
                for (var i = 0; i < values.Count; i++)
                {
                    if (values[i] <= 0) continue;
                    var start = (i + gap) / values.Count;
                    var end = (i + 1 - gap) / values.Count;
                    DrawDensity(mesh, progress, start, end, values[i], values[i], line: false,
                        frequencyAngle: (start + end) * 0.5f);
                }
            }
        }

        if (_densityAligned && settings.ShowDeaths)
        {
            var size = 0.21f * Mathf.Clamp(settings.DeathMarkerSize, 100, 350) / 100f;
            for (var i = 0; i < _deaths.Count; i++)
            {
                var death = _deaths[i];
                var tint = death.Imported ? new Color32(255, 221, 74, 255) : new Color32(245, 71, 78, 255);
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
        for (var dash = 0; dash < 7; dash++)
        {
            var dashRadius = radius + 0.2f + dash * 0.55f;
            Arc(mesh, progress - 0.0013f, progress + 0.0013f, dashRadius, dashRadius + 0.27f, Color.white);
        }
        Dot(mesh, Point(progress, radius + 1.45f), 0.23f, Color.white);
    }

    private void DrawDensity(VertexHelper mesh, float progress, float start, float end,
        float startDensity, float endDensity, bool line, float opacity = 1f, bool lightPassed = false,
        float? frequencyAngle = null)
    {
        var split = Mathf.Clamp(progress, start, end);
        var middle = Mathf.Lerp(startDensity, endDensity, (split - start) / (end - start));
        var shade = Plugin.Settings.ShadePassed;
        var passed = WithOpacity(lightPassed ? AreaOutlinePassed : GraphPassed, opacity);
        DrawDensityBand(mesh, start, split, startDensity, middle, line,
            shade ? passed : DensityColor(startDensity, opacity),
            shade ? passed : DensityColor(middle, opacity), reactive: !shade, frequencyAngle);
        DrawDensityBand(mesh, split, end, middle, endDensity, line,
            DensityColor(middle, opacity), DensityColor(endDensity, opacity), reactive: true, frequencyAngle);
    }

    private void DrawDensityBand(VertexHelper mesh, float start, float end,
        float startDensity, float endDensity, bool line, Color32 startColor, Color32 endColor, bool reactive,
        float? frequencyAngle, bool liveSpectrum = false)
    {
        if (end <= start) return;
        var settings = Plugin.Settings;
        var radius = Mathf.Clamp(settings.Radius, 6f, 9.5f);
        var baseline = radius + (settings.Inward ? -1.05f : 0.6f);
        var height = Mathf.Clamp(settings.GraphHeight, 0.5f, 4f);
        var amplitude = settings.Inward ? -Mathf.Min(height, baseline - 3.5f) : height;
        var maximum = liveSpectrum ? 1f : _maximum;
        var from = baseline + amplitude * Mathf.Clamp01(startDensity / maximum);
        var to = baseline + amplitude * Mathf.Clamp01(endDensity / maximum);
        var fromOther = line ? from - Mathf.Sign(amplitude) * 0.16f : baseline;
        var toOther = line ? to - Mathf.Sign(amplitude) * 0.16f : baseline;

        var resolution = Mathf.Max(1, Mathf.CeilToInt((end - start) * 90));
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

    private static Color32 DensityColor(float density, float opacity)
    {
        var limit = Plugin.Settings.HighlightPeaks ? DensityColors.Length - 1 : 3;
        var position = Mathf.Clamp(density / 2.5f, 0, limit);
        var lower = Mathf.Min(Mathf.FloorToInt(position), DensityColors.Length - 2);
        return WithOpacity(Color32.Lerp(DensityColors[lower], DensityColors[lower + 1], position - lower), opacity);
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
