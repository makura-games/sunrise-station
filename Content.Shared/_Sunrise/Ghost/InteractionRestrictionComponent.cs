using Content.Shared.Actions;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Shared._Sunrise.Ghost;

/// <summary>
/// Задаёт самозапрет на взаимодействие с миром (подбор, использование, выбрасывание и атаки).
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
[Access(typeof(InteractionRestrictionSystem))]
public sealed partial class InteractionRestrictionComponent : Component
{
    /// <summary>
    /// Действие, переключающее самозапрет на взаимодействие с миром.
    /// </summary>
    [DataField]
    public EntProtoId InteractionToggleAction = "SunriseActionAghostToggleInteraction";

    /// <summary>
    /// Выданная сущность действия переключения самозапрета.
    /// </summary>
    [AutoNetworkedField]
    public EntityUid? InteractionToggleActionEntity;

    /// <summary>
    /// Включён ли запрет на взаимодействие с миром (по умолчанию включён сразу при спавне).
    /// </summary>
    [DataField, AutoNetworkedField]
    public bool InteractionRestricted = true;

    /// <summary>
    /// Задержка повторного использования кнопки переключения.
    /// </summary>
    [DataField]
    public TimeSpan ToggleCooldown = TimeSpan.FromSeconds(3);
}

/// <summary>
/// Событие переключения самозапрета на взаимодействие с миром.
/// </summary>
public sealed partial class ToggleInteractionRestrictionActionEvent : InstantActionEvent;
