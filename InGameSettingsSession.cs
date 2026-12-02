using System;
using System.Reflection;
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

        var parent = template.transform.parent;
        var button = Object.Instantiate(template, parent, false);
        _button = button;
        button.name = "BeatOrbit Settings";
        button.onClick = new Button.ButtonClickedEvent();
        button.onClick.AddListener(ToggleVisibility);
        button.interactable = true;
        button.transform.SetAsLastSibling();
        if (parent.GetComponent<LayoutGroup>() == null && button.transform is RectTransform rect)
        {
            var bottom = rect.anchoredPosition.y;
            for (var i = 0; i < parent.childCount; i++)
                if (parent.GetChild(i) is RectTransform sibling && sibling != rect && sibling.GetComponent<Button>() != null)
                    bottom = Mathf.Min(bottom, sibling.anchoredPosition.y);
            rect.anchoredPosition = new Vector2(rect.anchoredPosition.x, bottom - rect.rect.height - 2f);
        }
        _buttonLabel = button.GetComponentInChildren<TMP_Text>(true);
        button.gameObject.SetActive(true);
        UpdateButtonLabel();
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
            _panel.gameObject.SetActive(visible);
        }
        UpdateButtonLabel();
    }

    private void UpdateButtonLabel()
    {
        if (_buttonLabel != null)
            _buttonLabel.text = Plugin.Settings.InGameSettingsVisible ? "BeatOrbit Settings: On" : "BeatOrbit Settings: Off";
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
            _panel.gameObject.SetActive(false);
            Object.Destroy(_panel.gameObject);
        }
    }
}
