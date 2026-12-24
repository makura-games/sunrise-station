using Content.Shared.Radio;
using Robust.Shared.Audio;
using Robust.Shared.Prototypes;

namespace Content.Server._Sunrise.Missions.Components;

/// <summary>
/// Консоль с доской миссий станции. Смотреть может любой, а брать миссии - только те, у кого есть доступ.
/// </summary>
[RegisterComponent, Access(typeof(StationMissionSystem))]
public sealed partial class StationMissionConsoleComponent : Component
{
    /// <summary>
    /// Канал, в который консоль сообщает о новых предложениях.
    /// </summary>
    [DataField]
    public ProtoId<RadioChannelPrototype> Channel = "Supply";

    /// <summary>
    /// Звук отказа.
    /// </summary>
    [DataField]
    public SoundSpecifier ErrorSound = new SoundCollectionSpecifier("CargoError");
}
