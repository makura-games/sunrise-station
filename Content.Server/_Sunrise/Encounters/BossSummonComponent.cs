using Robust.Shared.Audio;
using Robust.Shared.Prototypes;

namespace Content.Server._Sunrise.Encounters;

/// <summary>
/// Вещь, из которой по долгому прикосновению появляется босс. Победа над боссом уничтожает и её,
/// а после поражения игроков вещь снова ждёт прикосновения.
/// </summary>
[RegisterComponent, Access(typeof(BossSummonSystem))]
public sealed partial class BossSummonComponent : Component
{
    /// <summary>
    /// Кто появляется.
    /// </summary>
    [DataField(required: true)]
    public EntProtoId<BossEncounterComponent> Boss;

    /// <summary>
    /// Сколько нужно касаться вещи.
    /// </summary>
    [DataField]
    public TimeSpan Delay = TimeSpan.FromSeconds(3);

    /// <summary>
    /// Звук появления босса.
    /// </summary>
    [DataField]
    public SoundSpecifier? Sound;

    /// <summary>
    /// Что остаётся на месте вещи после победы над боссом.
    /// </summary>
    [DataField]
    public EntProtoId? Remains;

    /// <summary>
    /// Босс, который вышел из вещи и ещё не побеждён.
    /// </summary>
    [ViewVariables]
    public EntityUid? Summoned;
}
