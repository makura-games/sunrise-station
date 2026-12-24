using Robust.Shared.Audio;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Server._Sunrise.Nests;

/// <summary>
/// Останки гнезда. Каждый игрок успевает вытащить из них одну награду, а потом земля вокруг проваливается.
/// </summary>
[RegisterComponent, AutoGenerateComponentPause, Access(typeof(NestCollapseSystem))]
public sealed partial class NestCollapseComponent : Component
{
    /// <summary>
    /// Сколько времени остаётся до обвала.
    /// </summary>
    [DataField]
    public TimeSpan Delay = TimeSpan.FromSeconds(5);

    /// <summary>
    /// На сколько тайлов от середины проваливается земля. Двойка даёт площадку пять на пять.
    /// </summary>
    [DataField]
    public int Radius = 2;

    /// <summary>
    /// Что появляется на месте провалившейся земли.
    /// </summary>
    /// <remarks>Пропасть сюда ставить нельзя: она удаляет игроков.</remarks>
    [DataField(required: true)]
    public EntProtoId Ground;

    /// <summary>
    /// Что достаётся каждому, кто успел.
    /// </summary>
    [DataField(required: true)]
    public EntProtoId Reward;

    /// <summary>
    /// Звук в начале, когда останки начинают оседать.
    /// </summary>
    [DataField]
    public SoundSpecifier? WarningSound;

    /// <summary>
    /// Звук самого обвала.
    /// </summary>
    [DataField]
    public SoundSpecifier? CollapseSound;

    /// <summary>
    /// Кто уже забрал свою награду.
    /// </summary>
    [ViewVariables]
    public HashSet<EntityUid> Claimed = new();

    /// <summary>
    /// Когда земля провалится.
    /// </summary>
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan CollapseTime;
}
