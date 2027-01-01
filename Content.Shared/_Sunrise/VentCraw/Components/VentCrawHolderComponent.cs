using Content.Shared.Atmos;
using Content.Shared.Atmos.Components;
using Robust.Shared.Audio;
using Robust.Shared.Containers;
using Robust.Shared.GameStates;

namespace Content.Shared._Sunrise.VentCraw.Components;

/// <summary>Движется относительно грида, сохраняя пассажира в одном контейнере на всём пути.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState, AutoGenerateComponentPause]
public sealed partial class VentCrawHolderComponent : Component
{
    /// <summary>Контейнер пассажира на сервере.</summary>
    public Container Container = default!;

    /// <summary>Последняя достигнутая труба.</summary>
    [AutoNetworkedField]
    public EntityUid CurrentTube;

    /// <summary>Порт, через который пассажир попал в текущую трубу.</summary>
    [AutoNetworkedField]
    public PipeDirection Inlet;

    /// <summary>Слой входного порта, в том числе для дыхания.</summary>
    [AutoNetworkedField]
    public AtmosPipeLayer Layer;

    /// <summary>Цель незавершённого перехода.</summary>
    [AutoNetworkedField]
    public EntityUid? NextTube;

    /// <summary>Слой перехода. В коллекторе может отличаться от входного.</summary>
    [AutoNetworkedField]
    public AtmosPipeLayer NextLayer;

    /// <summary>Направление незавершённого перехода в координатах грида.</summary>
    [AutoNetworkedField]
    public PipeDirection Direction;

    /// <summary>Время начала перехода с учётом остатка предыдущего тика.</summary>
    [AutoNetworkedField, AutoPausedField]
    public TimeSpan Started;

    /// <summary>Длительность перехода на один тайл в секундах.</summary>
    [DataField, AutoNetworkedField]
    public float Speed = 0.15f;

    /// <summary>Последнее нажатие, ещё не использованное на развилке.</summary>
    [AutoNetworkedField]
    public PipeDirection Turn;

    /// <summary>До какого момента сохраняется краткое нажатие.</summary>
    [AutoNetworkedField, AutoPausedField]
    public TimeSpan TurnUntil;

    /// <summary>Остановка после потери цели до следующего нажатия.</summary>
    [AutoNetworkedField]
    public bool Stopped;

    /// <summary>Защита от повторного выхода при удалении контейнера.</summary>
    public bool Exiting;

    /// <summary>Момент последнего звука движения на сервере.</summary>
    public TimeSpan LastCrawl;

    /// <summary>Звук при переходе между трубами.</summary>
    [DataField]
    public SoundCollectionSpecifier CrawlSound = new("VentClaw", AudioParams.Default.WithVolume(5f));
}
