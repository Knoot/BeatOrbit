using IPA;
using SiraUtil.Zenject;
using Zenject;
using Logger = IPA.Logging.Logger;

namespace BeatOrbit;

[Plugin(RuntimeOptions.SingleStartInit)]
public sealed class Plugin
{
    internal static Logger Log { get; private set; } = null!;

    [Init]
    public Plugin(Logger log, Zenjector zenjector)
    {
        Log = log;
        zenjector.Install(Location.Menu, container =>
            container.Bind<MenuModelCapture>().AsSingle().NonLazy());
    }
}

internal sealed class MenuModelCapture
{
    internal static BeatmapLevelsModel? Model { get; private set; }

    [Inject]
    public MenuModelCapture([InjectOptional] BeatmapLevelsModel? model)
    {
        Model = model;
    }
}
