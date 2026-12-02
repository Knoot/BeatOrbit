using System.Threading;
using CountersPlus.Counters.Custom;
using TMPro;
using UnityEngine;
using Zenject;

namespace BeatOrbit;

public sealed class OrbitCounter : BasicCustomCounter
{
    [Inject] private AudioTimeSyncController _clock = null!;
    [Inject] private GameplayCoreSceneSetupData _setup = null!;
    [InjectOptional] private BeatmapLevelsModel? _model = null;
    [InjectOptional] private PlayerDataModel? _playerData = null;
    [InjectOptional] private ScoreController? _score = null;
    [InjectOptional] private SaberManager? _sabers = null;
    [InjectOptional] private PauseController? _pause = null;
    private GameObject? _root;
    private InGameSettingsSession? _settingsSession;
    private CancellationTokenSource? _request;

    public override void CounterInit()
    {
        CounterDestroy();
        if (CanvasUtility.GetCanvasFromID(Settings.CanvasID) == null) return;

        var text = CanvasUtility.CreateTextFromSettings(Settings);
        _root = text.gameObject;
        text.fontSize = 3;
        text.alignment = TextAlignmentOptions.Center;
        text.raycastTarget = false;

        var dialObject = new GameObject("BeatOrbit dial", typeof(RectTransform));
        dialObject.transform.SetParent(text.transform, false);
        var dial = dialObject.AddComponent<OrbitDial>();
        dial.rectTransform.sizeDelta = new Vector2(29, 29);
        dial.raycastTarget = false;
        var source = GraphSources.Shared;
        dial.Initialize(_clock, text, source.Selected == GraphSources.None);
        if (_score != null) dial.TrackScore(_score);
        ConfigurePersonalBest(dial);
        if (Plugin.Settings.InGameSettingsEnabled)
            _settingsSession = new InGameSettingsSession(_pause, () =>
            {
                var canvas = CanvasUtility.GetCanvasFromID(-1);
                return canvas != null
                    ? InGameSettingsPanel.Create(canvas, _root.layer, _sabers, dial, () => ReloadGraph(dial))
                    : null;
            });

        ReloadGraph(dial);
    }

    private void ReloadGraph(OrbitDial dial)
    {
        var source = GraphSources.Shared;
        _request?.Cancel();
        _request?.Dispose();
        dial.ResetGraph(source.Selected == GraphSources.None);
        _request = new CancellationTokenSource();
        dial.Analysis = source.Analyze(_model ?? MenuModelCapture.Model, _setup.beatmapKey,
            _setup.beatmapLevel.songDuration, _request.Token);
    }

    private void ConfigurePersonalBest(OrbitDial dial)
    {
        if (_score == null ||
            _setup.practiceSettings != null || _setup.transformedBeatmapData == null)
            return;

        var key = _setup.beatmapKey;
        var record = _playerData?.playerData.TryGetPlayerLevelStatsData(in key);
        if (record == null || !record.validScore || record.highScore <= 0) return;

        var mapMaximum = ScoreModel.ComputeMaxMultipliedScoreForBeatmap(_setup.transformedBeatmapData);
        if (mapMaximum > 0)
            dial.TrackPersonalBest(record.highScore, mapMaximum);
    }

    public override void CounterDestroy()
    {
        _request?.Cancel();
        _request?.Dispose();
        _request = null;
        _settingsSession?.Dispose();
        _settingsSession = null;
        if (_root != null)
        {
            _root.SetActive(false);
            UnityEngine.Object.Destroy(_root);
        }
        _root = null;
    }
}
