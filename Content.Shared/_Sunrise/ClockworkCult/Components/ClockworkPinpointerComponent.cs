
namespace Content.Shared._Sunrise.ClockworkCult.Components;

/// <summary>
/// Компонент заводного указателя, переключающегося между 3 деталями Сердца Ратвара (Dial → Upper → Lower).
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
}
