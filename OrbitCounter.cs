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
    private GameObject? _root;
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
        dial.Initialize(_clock, text);
        ConfigurePersonalBest(dial);

        var source = new BeatInsightSource();
        if (!source.SupportsDensity) return;
        var model = _model ?? MenuModelCapture.Model;
        if (model == null)
        {
            Plugin.Log.Warn("BeatOrbit: no BeatmapLevelsModel; showing timer.");
            return;
        }

        _request = new CancellationTokenSource();
        dial.Analysis = source.Analyze(model, _setup.beatmapKey, _request.Token);
    }

    private void ConfigurePersonalBest(OrbitDial dial)
    {
        if (!Plugin.Settings.GrayBelowPersonalBest || _score == null ||
            _setup.practiceSettings != null || _setup.transformedBeatmapData == null)
            return;

        var key = _setup.beatmapKey;
        var record = _playerData?.playerData.TryGetPlayerLevelStatsData(in key);
        if (record == null || !record.validScore || record.highScore <= 0) return;

        var mapMaximum = ScoreModel.ComputeMaxMultipliedScoreForBeatmap(_setup.transformedBeatmapData);
        if (mapMaximum > 0)
            dial.TrackPersonalBest(_score, record.highScore, mapMaximum);
    }

    public override void CounterDestroy()
    {
        _request?.Cancel();
        _request?.Dispose();
        _request = null;
        if (_root != null)
        {
            _root.SetActive(false);
            UnityEngine.Object.Destroy(_root);
        }
        _root = null;
    }
}
