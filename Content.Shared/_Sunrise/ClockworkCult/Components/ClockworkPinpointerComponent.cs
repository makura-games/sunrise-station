using Robust.Shared.Map;
namespace Content.Shared._Sunrise.ClockworkCult.Components;

/// <summary>
/// Заводной компас для поиска ритуальных зон и трёх деталей Сердца Ратвара.
/// </summary>
[RegisterComponent]
public sealed partial class ClockworkPinpointerComponent : Component
{
    /// <summary>
    /// Текущий режим поиска детали Сердца.
    /// </summary>
    [DataField]
    public ClockworkPartType TargetMode = ClockworkPartType.Dial;

    /// <summary>
    /// Была ли уже выполнена первичная активация (для корректного циклического переключения режимов).
    /// </summary>
    [DataField]
    public bool ModeInitialized;

    /// <summary>Позиция последней выбранной ритуальной зоны; -1 до первого переключения.</summary>
    [DataField]
    public int RitualZoneIndex = -1;

    /// <summary>Координаты зоны на гриде, не зависящие от существования исходного маяка.</summary>
    [DataField]
    public EntityCoordinates? RitualTarget;
}
