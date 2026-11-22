using Content.Shared.Research.Prototypes;

namespace Content.Shared._Sunrise.Lathe;

/// <summary>
/// Raised on a lathe in <see cref="Content.Shared.Lathe.SharedLatheSystem.CanProduce"/> to check additional custom currencies or operating conditions.
/// </summary>
[ByRefEvent]
public record struct LatheCanProduceEvent(EntityUid Lathe, LatheRecipePrototype Recipe, int Quantity, bool Cancelled = false);

/// <summary>
/// Raised on a lathe in <c>LatheSystem.TryStartProducing</c> before starting fabrication.
/// </summary>
[ByRefEvent]
public record struct LatheCanStartProducingEvent(EntityUid Lathe, bool Cancelled = false);

/// <summary>
/// Raised on a lathe when queueing a recipe to deduct custom currencies (such as faction power).
/// </summary>
[ByRefEvent]
public record struct LatheConsumeCurrencyEvent(EntityUid Lathe, LatheRecipePrototype Recipe, int Quantity, bool Cancelled = false);

/// <summary>
/// Raised on a lathe when a queued or active recipe is cancelled, aborted, or rolled back to refund custom currencies.
/// </summary>
[ByRefEvent]
public record struct LatheRefundCurrencyEvent(EntityUid Lathe, LatheRecipePrototype Recipe, int Quantity);

/// <summary>
/// Raised on a lathe when building <see cref="Content.Shared.Lathe.LatheUpdateState"/> to query optional secondary power currency for the UI.
/// </summary>
[ByRefEvent]
public record struct LatheGetAvailablePowerEvent(EntityUid Lathe, int? AvailablePower = null);
