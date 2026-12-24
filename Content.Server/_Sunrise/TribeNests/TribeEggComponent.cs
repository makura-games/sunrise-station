using Robust.Shared.Audio;

namespace Content.Server._Sunrise.TribeNests;

/// <summary>
/// Яйцо племени. Когда оно достанется призраку, решает его гнездо. Ничьё яйцо открыто всегда.
/// </summary>
[RegisterComponent, Access(typeof(TribeNestSystem))]
public sealed partial class TribeEggComponent : Component
{
    /// <summary>
    /// Звук, с которым трескается скорлупа.
    /// </summary>
    [DataField]
    public SoundSpecifier? HatchSound;

    /// <summary>
    /// Гнездо, которому принадлежит яйцо.
    /// </summary>
    [ViewVariables]
    public EntityUid? Nest;

    /// <summary>
    /// Что сейчас происходит с яйцом.
    /// </summary>
    [ViewVariables]
    public TribeEggState State = TribeEggState.Ready;
}

/// <summary>
/// Состояние яйца племени.
/// </summary>
public enum TribeEggState : byte
{
    /// <summary>
    /// Яйцо доступно призракам.
    /// </summary>
    Ready,

    /// <summary>
    /// Гнездо пока никого не выпускает: на сервере мало игроков, или племени уже достаточно.
    /// </summary>
    Asleep,

    /// <summary>
    /// Гнездо погибло, и из яйца никто не вылупится.
    /// </summary>
    Cold,
}
