using Content.Shared.Actions;

namespace Content.Shared._Sunrise.ClockworkCult;

/// <summary>
/// Переключает укрытие скарабея под окружающими объектами.
/// </summary>
public sealed partial class CogscarabHideActionEvent : InstantActionEvent;

/// <summary>
/// Включает личный поиск действующего Маяка Вестника для восстановления завода.
/// </summary>
public sealed partial class CogscarabFindBeaconActionEvent : InstantActionEvent;

/// <summary>
/// Действие просмотра состояния и прогресса Завесы Ратвара.
/// </summary>
public sealed partial class ClockworkStudyVeilActionEvent : InstantActionEvent
{
}

/// <summary>
/// Действие открытия меню подготовки магии Ратвара и зачарования.
/// </summary>
public sealed partial class ClockworkPrepareMagicActionEvent : InstantActionEvent
{
}

/// <summary>
/// Подготовленное действие, переключающее ауру касания Мидаса в пустой руке до расходования.
/// </summary>
public sealed partial class ClockworkMidasTouchActionEvent : InstantActionEvent
{
}
