using System;
using System.Collections.Generic;
using IPA.Loader;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.XR;
using UnityEngine.SceneManagement;
using VRUIControls;

namespace BeatOrbit;

internal sealed class InGameSettingsPanel : Graphic
{
    private const float Width = 32f;
    private const float Height = 52f;
    private const int RowsPerPage = 4;
    private const float FirstRowY = -27.6f;
    private const float RowSpacing = 3.25f;
    /* Meter display is temporarily disabled.
    private static readonly string[] BandNames = { "Bass", "Low Mid", "High Mid", "Treble" };
    private static readonly Color32[] BandColors =
    {
        new(54, 184, 232, 255), new(48, 204, 148, 255),
        new(170, 140, 246, 255), new(255, 190, 32, 255)
    };
    private static float BandX(int index) => -11.25f + 7.5f * index;
    */
    private static readonly Color32 Track = new(39, 49, 66, 255);
    private bool _hasAudioControls;
    private float SettingsOffset => _hasAudioControls ? 0f : 11f;
    private SaberManager? _sabers;
    private OrbitDial? _dial;
    private TMP_Text? _toggleLabel;
    private TMP_Text? _intensityLabel;
    private RectTransform? _sliderThumb;
    private bool _leftPressed;
    private bool _rightPressed;
    private VRPointer? _pausePointer;
    private bool _pausePressed;
    private Action? _reloadGraph;
    private readonly List<(string Name, Func<string> Value, Action<int> Change)> _settings = new();
    private readonly TMP_Text[] _rows = new TMP_Text[RowsPerPage];
    private TMP_Text? _pageLabel;
    private int _page;
    private int _selectedRow;
    private bool _desktopReplay;
    internal GameObject Container { get; private set; } = null!;

    internal static InGameSettingsPanel Create(Canvas canvas, int layer, SaberManager? sabers, OrbitDial dial, Action reloadGraph)
    {
        var screenType = PluginManager.GetPluginFromId("BeatLeader")?.Assembly?
            .GetType("BeatLeader.UI.Replayer.Desktop.ReplayerDesktopScreenSystem");
        var desktopReplay = screenType != null &&
            UnityEngine.Object.FindAnyObjectByType(screenType, FindObjectsInactive.Include) != null;
        var container = new GameObject("BeatOrbit In-Game Settings", typeof(RectTransform), typeof(Canvas));
        container.layer = desktopReplay ? 5 : layer;
        SceneManager.MoveGameObjectToScene(container, canvas.gameObject.scene);
        var panelCanvas = container.GetComponent<Canvas>();
        var panel = container;
        if (desktopReplay)
        {
            panelCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
            panelCanvas.sortingOrder = 1001;
            var scaler = container.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920, 1080);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;
            panel = new GameObject("Panel", typeof(RectTransform));
            panel.layer = container.layer;
            panel.transform.SetParent(container.transform, false);
        }
        else
        {
            // The gameplay HUD can be hidden while paused.
            panelCanvas.renderMode = RenderMode.WorldSpace;
            panelCanvas.worldCamera = canvas.worldCamera;
            panelCanvas.sortingLayerID = canvas.sortingLayerID;
            panelCanvas.sortingOrder = canvas.sortingOrder + 1;
            panelCanvas.additionalShaderChannels = canvas.additionalShaderChannels;
        }
        var rect = (RectTransform)panel.transform;
        rect.pivot = new Vector2(0.5f, (Height - 11f) / Height);
        rect.sizeDelta = new Vector2(Width, Height);
        if (desktopReplay)
        {
            const float scale = 10f;
            const float margin = 16f;
            rect.anchorMin = rect.anchorMax = Vector2.one;
            rect.localScale = Vector3.one * scale;
            rect.anchoredPosition = new Vector2(-Width * scale / 2 - margin, 11.5f * scale - margin);
        }
        else
        {
            var hudRect = (RectTransform)canvas.transform;
            var center = hudRect.rect.center + new Vector2(55f, 17f);
            rect.SetPositionAndRotation(hudRect.TransformPoint(center), hudRect.rotation);
            rect.localScale = hudRect.lossyScale;
        }

        var graphic = panel.AddComponent<InGameSettingsPanel>();
        graphic.Container = container;
        graphic._desktopReplay = desktopReplay;
        graphic._hasAudioControls = dial.HasAudioMaterial;
        graphic._sabers = desktopReplay ? null : sabers;
        graphic._dial = dial;
        graphic._reloadGraph = reloadGraph;
        if (!desktopReplay) graphic.material = BeatSaberMarkupLanguage.Utilities.ImageResources.NoGlowMat;
        graphic.raycastTarget = false;
        /*
        graphic.Label("BeatOrbit · AudioLink Debug", 0, 9.4f, 29, 1.65f);
        for (var i = 0; i < BandNames.Length; i++)
            graphic.Label(BandNames[i], BandX(i), 0.1f, 7.3f, 1.3f);
        graphic.Label("45 Hz", -12.4f, -9.4f, 6, 1.05f);
        graphic.Label("10 kHz", 12.4f, -9.4f, 6, 1.05f);
        */
        if (graphic._hasAudioControls)
        {
            graphic._toggleLabel = graphic.Label("", 0, -13.25f, 30, 1.4f);
            graphic._intensityLabel = graphic.Label("", 0, -16.3f, 30, 1.25f);
            graphic._sliderThumb = graphic.Label("│", 0, -18.65f, 2f, 1.8f).rectTransform;
            graphic.Label("PC: F7 toggle · F9 − · F10 +", 0, -21.1f, 30, 1.0f);
        }
        var offset = graphic.SettingsOffset;
        graphic._pageLabel = graphic.Label("", 0, -24.4f + offset, 30, 1.35f);
        for (var i = 0; i < RowsPerPage; i++)
            graphic._rows[i] = graphic.Label("", 0, FirstRowY - i * RowSpacing + offset, 30, 1.18f);
        graphic.Label("PgUp / PgDn page · arrow keys adjust", 0, -40.1f + offset, 31, 1.0f);
        graphic.AddSettings();
        graphic.RefreshControls();
        return graphic;
    }

    internal void UsePausePointer(VRPointer? pointer)
    {
        _pausePointer = _desktopReplay ? null : pointer;
        _pausePressed = pointer != null;
    }

    protected override void OnPopulateMesh(VertexHelper mesh)
    {
        mesh.Clear();
        /*
        Quad(mesh, -16, -11, 16, 11, new Color32(20, 25, 34, 245));
        for (var i = 0; i < BandNames.Length; i++)
        {
            var x = BandX(i);
            Quad(mesh, x - 1.8f, 1.4f, x + 1.8f, 7.9f, Track);
            Quad(mesh, x - 1.8f, 1.4f, x + 1.8f, 7.9f, BandColors[i], 3 + i);
        }

        Quad(mesh, -15.1f, -8.45f, 15.1f, -1.15f, Track);
        const int bars = 48;
        const float spacing = 30f / bars;
        for (var i = 0; i < bars; i++)
        {
            var fraction = (float)i / (bars - 1);
            var x = -15f + i * spacing;
            var tint = Color32.Lerp(BandColors[0], BandColors[3], fraction);
            Quad(mesh, x, -8.35f, x + spacing - 0.08f, -1.25f, tint, 16 + fraction);
        }
        */

        var offset = SettingsOffset;
        Quad(mesh, -16, -41f + offset, 16, -11.5f, new Color32(20, 25, 34, 245));
        if (_hasAudioControls)
        {
            Quad(mesh, -14, -14.6f, 14, -11.95f, Track);
            Quad(mesh, -14, -19.45f, 14, -17.85f, Track);
        }
        Quad(mesh, -14, -25.7f + offset, 14, -23.1f + offset, Track);
        for (var i = 0; i < RowsPerPage; i++)
        {
            var y = FirstRowY - i * RowSpacing + offset;
            Quad(mesh, -14, y - 1.3f, 14, y + 1.3f, Track);
        }
    }

    private void Update()
    {
        if (_pausePointer != null && _pausePointer.isActiveAndEnabled)
        {
            var controller = _pausePointer.lastSelectedVrController;
            if (controller != null && controller.viewAnchorTransform is { } anchor)
            {
                var pressed = controller.triggerValue >= (_pausePressed ? 0.45f : 0.7f);
                if (pressed) ApplyPointer(new Ray(anchor.position, anchor.forward), !_pausePressed);
                _pausePressed = pressed;
            }
        }
        else if (_sabers != null)
        {
            ReadHand(XRNode.LeftHand, _sabers.leftSaber, ref _leftPressed);
            ReadHand(XRNode.RightHand, _sabers.rightSaber, ref _rightPressed);
        }

        if (!Application.isFocused) return;
        if (_hasAudioControls)
        {
            if (Input.GetKeyDown(KeyCode.F7)) ToggleEffect();
            if (Input.GetKeyDown(KeyCode.F9)) SetIntensity(Plugin.Settings.AudioIntensity - 5);
            if (Input.GetKeyDown(KeyCode.F10)) SetIntensity(Plugin.Settings.AudioIntensity + 5);
        }
        if (Input.GetKeyDown(KeyCode.PageUp)) MovePage(-1);
        if (Input.GetKeyDown(KeyCode.PageDown)) MovePage(1);
        if (Input.GetKeyDown(KeyCode.UpArrow)) MoveRow(-1);
        if (Input.GetKeyDown(KeyCode.DownArrow)) MoveRow(1);
        if (Input.GetKeyDown(KeyCode.LeftArrow)) ChangeSelected(-1);
        if (Input.GetKeyDown(KeyCode.RightArrow)) ChangeSelected(1);
        if (!Input.GetMouseButton(0)) return;
        var clicked = Input.GetMouseButtonDown(0);
        if (_desktopReplay)
        {
            if (Cursor.lockState != CursorLockMode.Locked &&
                RectTransformUtility.ScreenPointToLocalPointInRectangle(rectTransform, Input.mousePosition, null, out var hit))
                ApplyPointerHit(hit, clicked);
        }
        else if (Camera.main is { } camera)
        {
            var ray = Cursor.lockState == CursorLockMode.Locked
                ? camera.ViewportPointToRay(new Vector3(0.5f, 0.5f))
                : camera.ScreenPointToRay(Input.mousePosition);
            ApplyPointer(ray, clicked);
        }
    }

    private void ReadHand(XRNode hand, Saber? saber, ref bool wasPressed)
    {
        var device = InputDevices.GetDeviceAtXRNode(hand);
        var pressed = device.TryGetFeatureValue(UnityEngine.XR.CommonUsages.trigger, out var trigger) &&
                      trigger >= (wasPressed ? 0.45f : 0.7f);
        var clicked = pressed && !wasPressed;
        wasPressed = pressed;
        if (!pressed || saber == null) return;

        ApplyPointer(new Ray(saber.transform.position, saber.transform.forward), clicked);
    }

    private void ApplyPointer(Ray ray, bool clicked)
    {
        var origin = rectTransform.InverseTransformPoint(ray.origin);
        var direction = rectTransform.InverseTransformVector(ray.direction);
        if (Mathf.Abs(direction.z) < 0.0001f) return;
        var distance = -origin.z / direction.z;
        if (distance < 0) return;
        ApplyPointerHit(origin + distance * direction, clicked);
    }

    private void ApplyPointerHit(Vector2 hit, bool clicked)
    {
        if (Mathf.Abs(hit.x) > 14.5f) return;

        var settingsY = hit.y - SettingsOffset;
        if (_hasAudioControls && clicked && hit.y is >= -14.6f and <= -11.95f)
            ToggleEffect();
        else if (_hasAudioControls && hit.y is >= -20f and <= -17.3f)
            SetIntensity(5 * Mathf.RoundToInt(Mathf.InverseLerp(-14f, 14f, hit.x) * 40));
        else if (clicked && settingsY is >= -25.7f and <= -23.1f)
            MovePage(hit.x < 0 ? -1 : 1);
        else if (clicked && settingsY is >= -38.7f and <= -26.2f)
        {
            var row = Mathf.RoundToInt((FirstRowY - settingsY) / RowSpacing);
            if (row < 0 || row >= RowsPerPage || _page * RowsPerPage + row >= _settings.Count) return;
            _selectedRow = row;
            ChangeSelected(hit.x < 0 ? -1 : 1);
        }
    }

    private void ToggleEffect()
    {
        Plugin.Settings.AudioReactiveGraph = !Plugin.Settings.AudioReactiveGraph;
        _dial?.ApplyAudioSettings();
        RefreshControls();
    }

    private void SetIntensity(int value)
    {
        var intensity = Mathf.Clamp(value, 0, 200);
        if (intensity == Plugin.Settings.AudioIntensity) return;
        Plugin.Settings.AudioIntensity = intensity;
        _dial?.ApplyAudioSettings();
        RefreshControls();
    }

    private void RefreshControls()
    {
        if (_hasAudioControls)
        {
            var intensity = Mathf.Clamp(Plugin.Settings.AudioIntensity, 0, 200);
            _toggleLabel!.text = Plugin.Settings.AudioReactiveGraph ? "Audio reactive graph: On" : "Audio reactive graph: Off";
            _intensityLabel!.SetText("Audio intensity: {0}%", intensity);
            _sliderThumb!.anchoredPosition = new Vector2(Mathf.Lerp(-14f, 14f, intensity / 200f), -18.65f);
        }
        _pageLabel!.text = $"‹     Settings {_page + 1}/{PageCount}     ›";
        for (var i = 0; i < RowsPerPage; i++)
        {
            var index = _page * RowsPerPage + i;
            _rows[i].text = index < _settings.Count
                ? $"‹   {_settings[index].Name}: {_settings[index].Value()}   ›" : "";
            _rows[i].color = i == _selectedRow ? new Color32(85, 218, 255, 255) : new Color32(190, 203, 222, 255);
        }
    }

    private int PageCount => (_settings.Count + RowsPerPage - 1) / RowsPerPage;

    private void MovePage(int step)
    {
        _page = (_page + step + PageCount) % PageCount;
        _selectedRow = 0;
        RefreshControls();
    }

    private void MoveRow(int step)
    {
        var count = Mathf.Min(RowsPerPage, _settings.Count - _page * RowsPerPage);
        _selectedRow = (_selectedRow + count + step) % count;
        RefreshControls();
    }

    private void ChangeSelected(int step)
    {
        _settings[_page * RowsPerPage + _selectedRow].Change(step);
        _dial?.RefreshAppearance();
        RefreshControls();
    }

    private void AddSettings()
    {
        var settings = Plugin.Settings;
        var source = GraphSources.Shared;
        AddChoice("Style", () => settings.GraphStyle, value => settings.GraphStyle = value, OrbitDial.GraphStyles);
        if (source.HasGraph)
            AddChoice("Source", () => source.Selected, value => { settings.GraphMetric = value; _reloadGraph?.Invoke(); },
                Array.ConvertAll(source.Options, item => (string)item));
        if (source.HasSegmentCount)
            _settings.Add(("Resolution", () => !source.SupportsResolution(source.Selected) ? "Unavailable"
                    : source.UsesAuto(source.Selected) ? "Auto" : GraphResolution.ManualCount.ToString(),
                step =>
                {
                    if (!source.SupportsResolution(source.Selected)) return;
                    var mode = source.UsesAuto(source.Selected) ? 0 : (GraphResolution.ManualCount + 15) / 30;
                    mode = (mode + step + 13) % 13;
                    settings.GraphResolutionMode = mode == 0 ? "Auto" : "Manual";
                    if (mode != 0) settings.GraphSegments = mode * 30;
                    _reloadGraph?.Invoke();
                }));
        AddToggle("Gray passed", () => settings.ShadePassed, value => settings.ShadePassed = value);
        AddToggle("Highlight peaks", () => settings.HighlightPeaks, value => settings.HighlightPeaks = value);
        AddNumber("Ring radius", () => settings.Radius, value => settings.Radius = value, 6f, 9.5f, 0.1f);
        AddNumber("Ring thickness", () => settings.RingThickness, value => settings.RingThickness = value, 0.2f, 1.2f, 0.05f);
        AddNumber("Timer font size", () => settings.TimerFontSize, value => settings.TimerFontSize = value, 1.5f, 4.5f, 0.1f);
        AddNumber("Graph height", () => settings.GraphHeight, value => settings.GraphHeight = value, 0.5f, 4f, 0.1f);
        AddNumber("Graph opacity", () => settings.GraphOpacity, value => settings.GraphOpacity = value, 0f, 1f, 0.05f);
        AddToggle("Grow inward", () => settings.Inward, value => settings.Inward = value);
        if (source.Insight.SupportsMapAnalysis)
        {
            AddToggle("Death markers", () => settings.ShowDeaths, value =>
            {
                settings.ShowDeaths = value;
                if (value) _reloadGraph?.Invoke();
            });
            AddChoice("Marker shape", () => settings.DeathMarkerShape, value => settings.DeathMarkerShape = value, "Dots", "Crosses");
            _settings.Add(("Marker size", () => $"{settings.DeathMarkerSize}%",
                step => settings.DeathMarkerSize = Mathf.Clamp(settings.DeathMarkerSize + step * 10, 100, 350)));
        }
        AddToggle("Position marker", () => settings.ShowPointer, value => settings.ShowPointer = value);
        AddChoice("Timer mode", () => settings.TimerMode, value => settings.TimerMode = value, OrbitAppearance.TimerModes);
        AddToggle("Use below-PB color", () => settings.GrayBelowPersonalBest, value => settings.GrayBelowPersonalBest = value);
        AddChoice("Text color mode", () => settings.TextColorMode, value => settings.TextColorMode = value, OrbitAppearance.ColorModes);
        AddChoice("Ring color mode", () => settings.RingColorMode, value => settings.RingColorMode = value, OrbitAppearance.ColorModes);
        if (source.HasGraph)
            AddChoice("Map palette", () => settings.MapPalette, value => settings.MapPalette = value, OrbitAppearance.MapPalettes);
        if (AudioReactiveMaterial.IsAvailable)
            AddChoice("Spectrum palette", () => settings.SpectrumPalette, value => settings.SpectrumPalette = value, OrbitAppearance.SpectrumPalettes);

        var targets = new System.Collections.Generic.List<OrbitColor>();
        for (var i = 0; i < OrbitAppearance.ColorCount; i++)
        {
            var slot = (OrbitColor)i;
            if (OrbitAppearance.IsAvailable(slot, source))
                targets.Add(slot);
        }
        var target = 0;
        _settings.Add(("Color", () => OrbitAppearance.Name(targets[target]),
            step => target = (target + step + targets.Count) % targets.Count));
        AddColorChannel("Red", () => targets[target], 0);
        AddColorChannel("Green", () => targets[target], 1);
        AddColorChannel("Blue", () => targets[target], 2);
        _settings.Add(("Reset colors", () => "Restore defaults", _ => OrbitAppearance.Reset()));
    }

    private void AddColorChannel(string name, Func<OrbitColor> selected, int channel)
    {
        _settings.Add((name, () => OrbitAppearance.Get(selected())[channel].ToString(), step =>
        {
            var slot = selected();
            var color = OrbitAppearance.Get(slot);
            color[channel] = (byte)Mathf.Clamp(color[channel] + step * 5, 0, 255);
            OrbitAppearance.Set(slot, color);
        }));
    }

    private void AddChoice(string name, Func<string> get, Action<string> set, params string[] values) =>
        _settings.Add((name, get, step => set(values[(Mathf.Max(0, Array.IndexOf(values, get())) + step + values.Length) % values.Length])));

    private void AddToggle(string name, Func<bool> get, Action<bool> set) =>
        _settings.Add((name, () => get() ? "On" : "Off", _ => set(!get())));

    private void AddNumber(string name, Func<float> get, Action<float> set, float min, float max, float increment) =>
        _settings.Add((name, () => $"{get():0.00}", step =>
            set(Mathf.Clamp(Mathf.Round((get() + step * increment) * 100f) / 100f, min, max))));

    private TMP_Text Label(string value, float x, float y, float width, float size)
    {
        var item = new GameObject(value, typeof(RectTransform));
        item.layer = gameObject.layer;
        var rect = (RectTransform)item.transform;
        rect.SetParent(transform, false);
        rect.anchorMin = rect.anchorMax = rectTransform.pivot;
        rect.anchoredPosition = new Vector2(x, y);
        rect.sizeDelta = new Vector2(width, 2.2f);
        var label = item.AddComponent<TextMeshProUGUI>();
        label.font = BeatSaberMarkupLanguage.BeatSaberUI.MainTextFont;
        label.text = value;
        label.fontSize = size;
        label.alignment = TextAlignmentOptions.Center;
        label.raycastTarget = false;
        label.color = new Color32(190, 203, 222, 255);
        return label;
    }

    private static void Quad(VertexHelper mesh, float x0, float y0, float x1, float y1, Color32 tint, float signal = 0)
    {
        var index = mesh.currentVertCount;
        var uv = new Vector2(0.5f, 0.5f);
        mesh.AddVert(new Vector3(x0, y0, 0), tint, uv);
        mesh.AddVert(new Vector3(x0, y1, 0), tint, uv);
        mesh.AddVert(new Vector3(x1, y1, 0), tint, uv);
        mesh.AddVert(new Vector3(x1, y0, 0), tint, uv);
        mesh.AddTriangle(index, index + 1, index + 2);
        mesh.AddTriangle(index + 2, index + 3, index);
    }

}
