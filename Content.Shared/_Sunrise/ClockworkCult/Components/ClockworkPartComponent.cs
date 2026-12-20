using Robust.Shared.GameStates;
using Robust.Shared.Serialization;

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
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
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

}
