using System;
using System.Threading.Tasks;
using BeatInsight.Mod;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace BeatOrbit;

internal sealed class OrbitDial : Graphic
{
    private static readonly Color32 RingPassed = new(85, 218, 255, 255);
    private static readonly Color32 RingFuture = new(51, 59, 75, 255);
    private static readonly Color32 BarPassed = new(45, 45, 45, 255);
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
    private DensityTimeline? _timeline;
    private float _maximum;
    private float _progress = -1;
    private int _second = -1;
    private int _duration = -1;
    private int _percent = -1;
    private bool _densityAligned;
    internal Task<DensityTimeline?>? Analysis { get; set; }

    internal void Initialize(AudioTimeSyncController clock, TMP_Text label)
    {
        _clock = clock;
        _label = label;
        Update();
    }

    private void Update()
    {
        if (_clock == null) return;
        if (Analysis is { IsCompleted: true } analysis)
        {
            Analysis = null;
            _timeline = analysis.Result;
            if (_timeline?.Status == DensityStatus.Available)
            {
                foreach (var density in _timeline.Segments)
                    _maximum = Mathf.Max(_maximum, density);
            }
            else if (_timeline?.Reason is string reason)
            {
                Plugin.Log.Warn($"BeatOrbit density unavailable: {reason}");
            }
            SetVerticesDirty();
        }

        var length = _clock.songLength;
        var time = _clock.songTime;
        var validClock = length > 0 && !float.IsInfinity(length) &&
                         !float.IsNaN(time) && !float.IsInfinity(time);
        time = validClock ? Mathf.Clamp(time, 0, length) : 0;
        var progress = validClock ? time / length : 0;
        var aligned = validClock && _timeline?.DurationSeconds is float duration &&
                      Mathf.Abs(duration - length) <= 0.25f;

        var second = Mathf.FloorToInt(time);
        var total = validClock ? Mathf.FloorToInt(length) : 0;
        var percent = Mathf.FloorToInt(progress * 100);
        if (second != _second || total != _duration || percent != _percent)
        {
            _second = second;
            _duration = total;
            _percent = percent;
            _label.text = $"{second / 60}:{second % 60:00}\n<size=48%><color=#9CAFC8>/ {total / 60}:{total % 60:00}</color></size>\n<size=53%><color=#55DAFF>{percent}%</color></size>";
        }

        if (progress == _progress && aligned == _densityAligned) return;
        _progress = progress;
        _densityAligned = aligned;
        SetVerticesDirty();
    }

    protected override void OnPopulateMesh(VertexHelper mesh)
    {
        mesh.Clear();
        var progress = Mathf.Clamp01(_progress);
        const int steps = 90;
        for (var i = 0; i < steps; i++)
        {
            var start = (float)i / steps;
            var end = (float)(i + 1) / steps;
            var split = Mathf.Clamp(progress, start, end);
            Arc(mesh, start, split, 7.35f, 7.9f, RingPassed);
            Arc(mesh, split, end, 7.35f, 7.9f, RingFuture);
        }

        if (progress > 0 && progress < 1)
        {
            Dot(mesh, Point(0, 7.625f), 0.275f, RingPassed);
            Dot(mesh, Point(progress, 7.625f), 0.275f, RingPassed);
        }

        if (_densityAligned && _timeline?.Status == DensityStatus.Available && _maximum > 0)
        {
            var values = _timeline.Segments;
            for (var i = 0; i < values.Count; i++)
            {
                var height = 2.9f * Mathf.Clamp01(values[i] / _maximum);
                if (height <= 0) continue;
                var start = (i + 0.29f) / values.Count;
                var end = (i + 0.71f) / values.Count;
                var split = Mathf.Clamp(progress, start, end);
                Arc(mesh, start, split, 8.5f, 8.5f + height, BarPassed);
                Arc(mesh, split, end, 8.5f, 8.5f + height, DensityColor(values[i]));
            }
        }

        for (var dash = 0; dash < 7; dash++)
        {
            var radius = 8.1f + dash * 0.55f;
            Arc(mesh, progress - 0.0013f, progress + 0.0013f, radius, radius + 0.27f, Color.white);
        }
        Dot(mesh, Point(progress, 9.35f), 0.23f, Color.white);
    }

    private static Color32 DensityColor(float density)
    {
        var position = Mathf.Clamp(density / 2.5f, 0, DensityColors.Length - 1);
        var lower = Mathf.Min(Mathf.FloorToInt(position), DensityColors.Length - 2);
        return Color32.Lerp(DensityColors[lower], DensityColors[lower + 1], position - lower);
    }

    private static void Dot(VertexHelper mesh, Vector2 center, float radius, Color32 tint)
    {
        const int sides = 12;
        var index = mesh.currentVertCount;
        mesh.AddVert(center, tint, Vector2.zero);
        for (var side = 0; side < sides; side++)
        {
            mesh.AddVert(center + Point((float)side / sides, radius), tint, Vector2.zero);
            mesh.AddTriangle(index, index + 1 + side, index + 1 + (side + 1) % sides);
        }
    }

    private static void Arc(VertexHelper mesh, float start, float end,
        float inner, float outer, Color32 tint)
    {
        if (end <= start) return;
        var index = mesh.currentVertCount;
        mesh.AddVert(Point(start, inner), tint, Vector2.zero);
        mesh.AddVert(Point(start, outer), tint, Vector2.zero);
        mesh.AddVert(Point(end, outer), tint, Vector2.zero);
        mesh.AddVert(Point(end, inner), tint, Vector2.zero);
        mesh.AddTriangle(index, index + 1, index + 2);
        mesh.AddTriangle(index + 2, index + 3, index);
    }

    private static Vector2 Point(float fraction, float radius)
    {
        var angle = fraction * 2 * Mathf.PI;
        return new Vector2(Mathf.Sin(angle), Mathf.Cos(angle)) * radius;
    }
}
