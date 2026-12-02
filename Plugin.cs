using System;
using IPA;
using IPA.Config;
using IPA.Config.Stores;
using BeatSaberMarkupLanguage.MenuButtons;
using SiraUtil.Zenject;
using Zenject;
using Logger = IPA.Logging.Logger;

namespace BeatOrbit;

[Plugin(RuntimeOptions.SingleStartInit)]
public sealed class Plugin
{
    internal static Logger Log { get; private set; } = null!;
    internal static OrbitConfig Settings { get; private set; } = new();

    [Init]
    public Plugin(Logger log, Zenjector zenjector, Config config)
    {
        Log = log;
        Settings = config.Generated<OrbitConfig>();
        zenjector.Install(Location.Menu, container =>
        {
            container.Bind<MenuModelCapture>().AsSingle().NonLazy();
            container.BindInterfacesTo<OrbitMenuButton>().AsSingle();
        });
    }
}

internal sealed class OrbitMenuButton : IInitializable, IDisposable
{
    private readonly MenuButtons _buttons;
    private readonly MenuButton _button = new("BeatOrbit", OrbitSettingsFlow.Open);

    [Inject]
    public OrbitMenuButton(MenuButtons buttons) => _buttons = buttons;

    public void Initialize()
    {
        _ = GraphSources.Shared.Selected;
        _buttons.RegisterButton(_button);
        Plugin.Log.Info("Registered BeatOrbit in the MODS menu.");
    }

    public void Dispose() => _buttons.UnregisterButton(_button);
}

public class OrbitConfig
{
    public virtual string GraphStyle { get; set; } = "Bars";
    public virtual bool Inward { get; set; }
    public virtual string TimerMode { get; set; } = "Elapsed";
    public virtual float Radius { get; set; } = 7.9f;
    public virtual float GraphHeight { get; set; } = 2.9f;
    public virtual float GraphOpacity { get; set; } = 1f;
    public virtual int GraphSegments { get; set; } = 90;
    public virtual bool ShadePassed { get; set; } = true;
    public virtual bool HighlightPeaks { get; set; } = true;
    public virtual bool ShowPointer { get; set; } = true;
    public virtual bool GrayBelowPersonalBest { get; set; } = true;
    public virtual string GraphMetric { get; set; } = "Density";
    public virtual bool ShowDeaths { get; set; } = true;
    public virtual string DeathMarkerShape { get; set; } = "Dots";
    public virtual int DeathMarkerSize { get; set; } = 100;
    public virtual bool AudioReactiveGraph { get; set; } = true;
    public virtual int AudioIntensity { get; set; } = 100;
    public virtual bool InGameSettingsEnabled { get; set; }
    public virtual bool InGameSettingsVisible { get; set; }
}

internal sealed class MenuModelCapture
{
    // Gameplay can reuse the game-owned model without extending its lifetime.
    private static WeakReference<BeatmapLevelsModel>? _model;

    internal static BeatmapLevelsModel? Model =>
        _model != null && _model.TryGetTarget(out var model) ? model : null;

    [Inject]
    public MenuModelCapture([InjectOptional] BeatmapLevelsModel? model)
    {
        _model = model == null ? null : new WeakReference<BeatmapLevelsModel>(model);
    }
}
