using Robust.Shared.GameStates;

namespace Content.Shared._Sunrise.ClockworkCult.Components;

/// <summary>
/// Компонент заводного указателя, переключающегося между 3 деталями Сердца Ратвара (Dial → Upper → Lower).
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class ClockworkPinpointerComponent : Component
{
    /// <summary>
    /// Текущий режим поиска детали Сердца.
    /// </summary>
    [DataField, AutoNetworkedField]
    public ClockworkPartType TargetMode = ClockworkPartType.Dial;

    /// <summary>
    /// Была ли уже выполнена первичная активация (для корректного циклического переключения режимов).
    /// </summary>
    [DataField, AutoNetworkedField]
    public bool ModeInitialized;
}
