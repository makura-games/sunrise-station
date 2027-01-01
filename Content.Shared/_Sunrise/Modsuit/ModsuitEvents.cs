using Content.Shared._Sunrise.Modsuit.Components;
using Content.Shared.Actions;
using Robust.Shared.Map;
using Robust.Shared.Serialization;

namespace Content.Shared._Sunrise.Modsuit;

/// <summary>
/// Действие: разложить или сложить детали костюма.
/// </summary>
public sealed partial class ModsuitToggleDeployEvent : InstantActionEvent;

/// <summary>
/// Действие: включить или выключить костюм.
/// </summary>
public sealed partial class ModsuitToggleActiveEvent : InstantActionEvent;

/// <summary>
/// Действие: открыть или закрыть круговое меню модулей.
/// </summary>
public sealed partial class ModsuitToggleQuickMenuEvent : InstantActionEvent;

/// <summary>
/// Действие: включить или применить модуль.
/// </summary>
public sealed partial class ModsuitModuleActionEvent : InstantActionEvent;

/// <summary>
/// Действие: применить модуль к выбранной точке.
/// </summary>
public sealed partial class ModsuitModuleTargetActionEvent : WorldTargetActionEvent;

/// <summary>
/// Обёртка для событий костюма, которые он передаёт установленным модулям.
/// </summary>
[ByRefEvent]
public record struct ModsuitModuleRelayedEvent<TEvent>(Entity<ModsuitComponent> Modsuit, TEvent Args)
{
    // Поле вместо свойства, чтобы модули могли менять вложенное событие по ссылке.
    public TEvent Args = Args;
}

/// <summary>
/// Поднимается на модулях, когда блок управления надели в подходящий слот.
/// </summary>
[ByRefEvent]
public readonly record struct ModsuitWornEvent(EntityUid Wearer);

/// <summary>
/// Поднимается на модулях, когда кто-то хочет управлять костюмом.
/// </summary>
/// <param name="User">Кто управляет костюмом.</param>
/// <param name="Reason">Ключ локализации причины отказа.</param>
[ByRefEvent]
public record struct ModsuitOperateAttemptEvent(EntityUid User, LocId? Reason = null, bool Cancelled = false);

/// <summary>
/// Поднимается на модулях перед выключением костюма владельцем.
/// </summary>
/// <param name="Reason">Ключ локализации причины отказа.</param>
[ByRefEvent]
public record struct ModsuitDeactivateAttemptEvent(LocId? Reason = null, bool Cancelled = false);

/// <summary>
/// Поднимается на модулях, чтобы узнать время герметизации одной детали.
/// </summary>
[ByRefEvent]
public record struct ModsuitGetSealDelayEvent(TimeSpan Delay);

/// <summary>
/// Поднимается на устанавливаемом модуле, когда его пробуют поставить в костюм.
/// </summary>
/// <param name="Modsuit">Костюм, в который ставят модуль.</param>
/// <param name="Reason">Ключ локализации причины отказа.</param>
[ByRefEvent]
public record struct ModsuitModuleInstallAttemptEvent(
    Entity<ModsuitComponent> Modsuit,
    LocId? Reason = null,
    bool Cancelled = false);

/// <summary>
/// Поднимается на модуле после установки в костюм.
/// </summary>
[ByRefEvent]
public readonly record struct ModsuitModuleInstalledEvent(Entity<ModsuitComponent> Modsuit);

/// <summary>
/// Поднимается на модуле после извлечения из костюма.
/// </summary>
[ByRefEvent]
public readonly record struct ModsuitModuleRemovedEvent(Entity<ModsuitComponent> Modsuit);

/// <summary>
/// Поднимается на модуле, когда его эффект должен заработать.
/// </summary>
/// <param name="Wearer">Владелец костюма.</param>
/// <param name="Anchor">Деталь или блок управления, на котором держится модуль.</param>
[ByRefEvent]
public readonly record struct ModsuitModuleEnabledEvent(
    Entity<ModsuitComponent> Modsuit,
    EntityUid Wearer,
    EntityUid Anchor);

/// <summary>
/// Поднимается на модуле, когда его эффект должен прекратиться.
/// </summary>
/// <param name="Wearer">Владелец костюма.</param>
/// <param name="Anchor">Деталь или блок управления, на котором держится модуль.</param>
[ByRefEvent]
public readonly record struct ModsuitModuleDisabledEvent(
    Entity<ModsuitComponent> Modsuit,
    EntityUid Wearer,
    EntityUid Anchor);

/// <summary>
/// Поднимается на модуле, когда его накладки рисуют на владельце костюма.
/// </summary>
/// <param name="Active">Рисовать модуль работающим.</param>
[ByRefEvent]
public record struct ModsuitModuleGetVisualsEvent(bool Active);

/// <summary>
/// Поднимается на модуле перед включением или применением.
/// </summary>
/// <param name="Target">Точка, к которой применяют модуль, если её выбирали.</param>
/// <param name="Reason">Ключ локализации причины отказа.</param>
[ByRefEvent]
public record struct ModsuitModuleUseAttemptEvent(
    Entity<ModsuitComponent> Modsuit,
    EntityUid Wearer,
    EntityCoordinates? Target,
    LocId? Reason = null,
    bool Cancelled = false);

/// <summary>
/// Поднимается на модуле при разовом применении. Без <see cref="Handled"/> заряд и перезарядка не тратятся.
/// </summary>
/// <param name="Target">Точка, к которой применяют модуль, если её выбирали.</param>
[ByRefEvent]
public record struct ModsuitModuleUsedEvent(
    Entity<ModsuitComponent> Modsuit,
    EntityUid Wearer,
    EntityCoordinates? Target,
    bool Handled = false);

/// <summary>
/// Сообщает владельцу костюма, кого засёк сонар.
/// </summary>
[Serializable, NetSerializable]
public sealed class ModsuitSonarPingEvent(NetEntity module, List<NetCoordinates> targets) : EntityEventArgs
{
    public readonly NetEntity Module = module;
    public readonly List<NetCoordinates> Targets = targets;
}
