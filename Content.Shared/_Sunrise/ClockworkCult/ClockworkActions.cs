using Content.Shared.Actions;

namespace Content.Shared._Sunrise.ClockworkCult;

/// <summary>
/// Переключает укрытие скарабея под окружающими объектами.
/// </summary>
public sealed partial class CogscarabHideActionEvent : InstantActionEvent;

/// <summary>
/// Action to inspect the current state and progress of Ratvar's Veil.
/// </summary>
public sealed partial class ClockworkStudyVeilActionEvent : InstantActionEvent
{
}

/// <summary>
/// Action to open the Ratvar magic preparation and enchantment menu.
/// </summary>
public sealed partial class ClockworkPrepareMagicActionEvent : InstantActionEvent
{
}

/// <summary>
/// Prepared action that toggles the Midas Touch aura in an empty hand until consumed.
/// </summary>
public sealed partial class ClockworkMidasTouchActionEvent : InstantActionEvent
{
}
