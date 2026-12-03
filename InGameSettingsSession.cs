using System;
using System.Reflection;
using BGLib.Polyglot;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using VRUIControls;
using Object = UnityEngine.Object;

namespace BeatOrbit;

internal sealed class InGameSettingsSession : IDisposable
{
    private static readonly FieldInfo? PauseMenuField = typeof(PauseController)
        .GetField("_pauseMenuManager", BindingFlags.Instance | BindingFlags.NonPublic);
    private static readonly FieldInfo? ContinueButtonField = typeof(PauseMenuManager)
        .GetField("_continueButton", BindingFlags.Instance | BindingFlags.NonPublic);
    private static readonly FieldInfo? LevelBarField = typeof(PauseMenuManager)
        .GetField("_levelBar", BindingFlags.Instance | BindingFlags.NonPublic);
    private static readonly FieldInfo? PointerField = typeof(PauseMenuManager)
        .GetField("_vrPointer", BindingFlags.Instance | BindingFlags.NonPublic);

    private readonly PauseController? _pause;
    private readonly Func<InGameSettingsPanel?> _createPanel;
    private PauseMenuManager? _menu;
    private Button? _button;
    private TMP_Text? _buttonLabel;
    private InGameSettingsPanel? _panel;
    private VRPointer? _pausePointer;

    internal InGameSettingsSession(PauseController? pause, Func<InGameSettingsPanel?> createPanel)
    {
        _pause = pause != null ? pause : Object.FindAnyObjectByType<PauseController>(FindObjectsInactive.Include);
        _createPanel = createPanel;
        OrbitLocalization.Initialize();
        OrbitLocalization.Changed += UpdateButtonLabel;
        if (_pause != null)
        {
            _pause.didPauseEvent += OnPause;
            _pause.didResumeEvent += OnResume;
        }
        AddPauseButton();
        ApplyVisibility();
    }

    private void AddPauseButton()
    {
        if (_button != null) return;
        _menu = (_pause != null ? PauseMenuField?.GetValue(_pause) as PauseMenuManager : null)
            ?? Object.FindAnyObjectByType<PauseMenuManager>(FindObjectsInactive.Include);
        if (_menu == null || ContinueButtonField?.GetValue(_menu) is not Button template) return;

        var button = Object.Instantiate(template, template.transform.parent, false);
        button.gameObject.SetActive(false);
        _button = button;
        button.name = "BeatOrbit Settings";
        button.onClick = new Button.ButtonClickedEvent();
        button.onClick.AddListener(ToggleVisibility);
        button.interactable = true;
        if (button.transform is RectTransform rect)
        {
            var levelBar = (LevelBarField?.GetValue(_menu) as Component)?.transform as RectTransform;
            var reference = levelBar ?? template.transform.parent as RectTransform;
            if (reference != null && (levelBar?.parent ?? reference) is RectTransform host)
            {
                var size = rect.rect.size;
                var corner = reference.TransformPoint(new Vector3(reference.rect.xMin, reference.rect.yMax));
                rect.SetParent(host, true);
                rect.anchorMin = rect.anchorMax = host.pivot;
                rect.pivot = Vector2.zero;
                rect.sizeDelta = size;
                rect.localPosition = host.InverseTransformPoint(corner) + new Vector3(0, 2f);
                (button.GetComponent<LayoutElement>() ?? button.gameObject.AddComponent<LayoutElement>()).ignoreLayout = true;
            }
        }
        button.transform.SetAsLastSibling();
        foreach (var localizer in button.GetComponentsInChildren<LocalizedTextMeshProUGUI>(true))
        {
            localizer.enabled = false;
            Object.Destroy(localizer);
        }
        _buttonLabel = button.GetComponentInChildren<TMP_Text>(true);
        if (_buttonLabel != null) OrbitLocalization.FitLabel(_buttonLabel);
        UpdateButtonLabel();
        button.gameObject.SetActive(true);
    }

    private void ToggleVisibility()
    {
        Plugin.Settings.InGameSettingsVisible = !Plugin.Settings.InGameSettingsVisible;
        ApplyVisibility();
    }

    private void ApplyVisibility()
    {
        var visible = Plugin.Settings.InGameSettingsVisible;
        if (visible && _panel == null) _panel = _createPanel();
        if (_panel != null)
        {
            _panel.UsePausePointer(_pausePointer);
            _panel.Container.SetActive(visible);
        }
        UpdateButtonLabel();
    }

    private void UpdateButtonLabel()
    {
        if (_buttonLabel != null)
            _buttonLabel.text = OrbitLocalization.Format("PAUSE_SETTINGS",
                OrbitLocalization.Text(Plugin.Settings.InGameSettingsVisible ? "ON" : "OFF"));
    }

    private void OnPause()
    {
        AddPauseButton();
        _pausePointer = (_menu != null ? PointerField?.GetValue(_menu) as VRPointer : null)
            ?? Object.FindAnyObjectByType<VRPointer>()
            ?? Object.FindAnyObjectByType<VRPointer>(FindObjectsInactive.Include);
        ApplyVisibility();
    }

    private void OnResume()
    {
        _pausePointer = null;
        if (_panel != null) _panel.UsePausePointer(null);
    }

    public void Dispose()
    {
        OrbitLocalization.Changed -= UpdateButtonLabel;
        if (_pause != null)
        {
            _pause.didPauseEvent -= OnPause;
            _pause.didResumeEvent -= OnResume;
        }
        if (_button != null)
        {
            _button.onClick.RemoveListener(ToggleVisibility);
            _button.gameObject.SetActive(false);
            Object.Destroy(_button.gameObject);
        }
        if (_panel != null)
        {
            _panel.Container.SetActive(false);
            Object.Destroy(_panel.Container);
        }
    }
}
