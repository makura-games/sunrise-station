using Content.Shared.Damage;
using Robust.Shared.GameStates;
using Robust.Shared.Serialization;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Shared._Sunrise.ClockworkCult.Components;

/// <summary>Фиксированный набор печатей определяет их число во всех стадиях ритуала.</summary>
public static class ClockworkParts
{
    public static readonly IReadOnlyList<ClockworkPartType> Types = Enum.GetValues<ClockworkPartType>();
}

/// <summary>
/// Тип небесной детали, снимающей соответствующую печать с Сердца Ратвара.
/// </summary>
[Serializable, NetSerializable]
public enum ClockworkPartType : byte
{
    Dial,
    Upper,
    Lower
}

/// <summary>
/// Компонент потерянной детали Сердца Ратвара (циферблат, верхний или нижний механизм).
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState, AutoGenerateComponentPause]
public sealed partial class ClockworkPartComponent : Component
{
    /// <summary>
    /// Какую печать Сердца снимает данная деталь.
    /// </summary>
    [DataField, AutoNetworkedField]
    public ClockworkPartType PartType = ClockworkPartType.Dial;

    /// <summary>
    /// Длительность установки детали в Сердце.
    /// </summary>
    [DataField]
    public TimeSpan InstallDelay = TimeSpan.FromSeconds(5);

    /// <summary>
    /// Ожоговый урон не-культисту при попытке взять или потянуть деталь.
    /// </summary>
    [DataField]
    public DamageSpecifier NonCultistBurnDamage = new()
    {
        DamageDict = { ["Heat"] = 35 }
    };

    /// <summary>
    /// Кулдаун повторного ожогового урона при попытке не-культиста потянуть деталь.
    /// </summary>
    [DataField]
    public TimeSpan PullBurnCooldown = TimeSpan.FromSeconds(1.5);

    /// <summary>
    /// Время следующего допустимого ожогового урона при попытке потянуть деталь.
    /// </summary>
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField, AutoNetworkedField]
    public TimeSpan NextPullBurnTime = TimeSpan.Zero;
}
