using Content.Shared._Sunrise.Modsuit.Systems.Modules;
using Robust.Shared.Audio;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Shared._Sunrise.Modsuit.Components.Modules;

/// <summary>
/// Модуль, который при применении выдаёт в руку новый предмет.
/// </summary>
[RegisterComponent, NetworkedComponent]
[Access(typeof(DispenserModsuitModuleSystem))]
public sealed partial class DispenserModsuitModuleComponent : Component
{
    /// <summary>
    /// Предметы, один из которых выбирается случайно.
    /// </summary>
    [DataField(required: true)]
    public List<EntProtoId> Items = new();

    /// <summary>
    /// Звук выдачи.
    /// </summary>
    [DataField]
    public SoundSpecifier? Sound = new SoundPathSpecifier("/Audio/Machines/machine_vend.ogg", AudioParams.Default.WithVolume(-4f));
}
