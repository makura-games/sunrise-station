// ReSharper disable once CheckNamespace
namespace Content.Shared.Emag.Systems;

/// <summary>
/// Вызывается на цели в <see cref="EmagSystem.TryEmagEffect"/> после проверки иммунитета и заряда.
/// Отмена предотвращает <see cref="GotEmaggedEvent"/> и расход заряда.
/// </summary>
[ByRefEvent]
public record struct BeforeGotEmaggedEvent(EntityUid UserUid, EmagType Type, EntityUid? EmagUid = null, bool Cancelled = false);
