using Robust.Shared.Prototypes;

namespace Content.Shared._Sunrise.FactionWorkshop;

/// <summary>
/// Запрос текущей доступной энергии фракции для мастерской.
/// </summary>
[ByRefEvent]
public record struct GetFactionWorkshopPowerEvent(ProtoId<SunriseFactionPrototype>? Faction, int AvailablePower = 0, bool UsesPower = false);

/// <summary>
/// Запрос на списание энергии фракции для создания предмета в мастерской.
/// </summary>
[ByRefEvent]
public record struct TryConsumeFactionWorkshopPowerEvent(ProtoId<SunriseFactionPrototype>? Faction, int Cost, bool Success = false);

/// <summary>Возвращает ранее списанную энергию при отмене операции.</summary>
[ByRefEvent]
public record struct RefundFactionWorkshopPowerEvent(ProtoId<SunriseFactionPrototype>? Faction, int Amount);
