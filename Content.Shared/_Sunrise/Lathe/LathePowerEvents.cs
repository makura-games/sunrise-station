using Content.Shared.Research.Prototypes;

namespace Content.Shared._Sunrise.Lathe;

/// <summary>
/// Событие станка в <see cref="Content.Shared.Lathe.SharedLatheSystem.CanProduce"/> для проверки дополнительных валют и условий работы.
/// </summary>
[ByRefEvent]
public record struct LatheCanProduceEvent(EntityUid Lathe, LatheRecipePrototype Recipe, int Quantity, bool Cancelled = false);

/// <summary>
/// Событие станка в <c>LatheSystem.TryStartProducing</c> перед началом производства.
/// </summary>
[ByRefEvent]
public record struct LatheCanStartProducingEvent(EntityUid Lathe, bool Cancelled = false);

/// <summary>
/// Событие постановки рецепта в очередь станка для списания дополнительных валют, например энергии фракции.
/// </summary>
[ByRefEvent]
public record struct LatheConsumeCurrencyEvent(EntityUid Lathe, LatheRecipePrototype Recipe, int Quantity, bool Cancelled = false, int ReservedPower = 0);

/// <summary>
/// Событие отмены или отката рецепта станка для возврата дополнительных валют.
/// </summary>
[ByRefEvent]
public record struct LatheRefundCurrencyEvent(EntityUid Lathe, LatheRecipePrototype Recipe, int Quantity, int? ReservedPower = null);

/// <summary>
/// Событие построения <see cref="Content.Shared.Lathe.LatheUpdateState"/> для запроса дополнительной валюты интерфейса.
/// </summary>
[ByRefEvent]
public record struct LatheGetAvailablePowerEvent(EntityUid Lathe, int? AvailablePower = null);
