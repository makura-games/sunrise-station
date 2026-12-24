using Content.Server._Sunrise.Missions.Targets;
using Content.Shared.Tools;
using Robust.Shared.Audio;
using Robust.Shared.Prototypes;

namespace Content.Server._Sunrise.Missions.Components;

/// <summary>
/// Цель миссии, которую нужно настроить на месте.
/// </summary>
[RegisterComponent, Access(typeof(MissionTargetActivatedSystem))]
public sealed partial class MissionTargetActivatedComponent : Component
{
    /// <summary>
    /// Какое качество инструмента нужно. Без значения хватит свободной руки.
    /// </summary>
    [DataField]
    public ProtoId<ToolQualityPrototype>? Tool;

    /// <summary>
    /// Сколько длится настройка.
    /// </summary>
    [DataField]
    public TimeSpan Delay = TimeSpan.FromSeconds(8);

    /// <summary>
    /// Звук в конце настройки.
    /// </summary>
    [DataField]
    public SoundSpecifier? Sound;

    /// <summary>
    /// Настроена ли цель. Остаётся и после миссии.
    /// </summary>
    [ViewVariables]
    public bool Activated;
}
