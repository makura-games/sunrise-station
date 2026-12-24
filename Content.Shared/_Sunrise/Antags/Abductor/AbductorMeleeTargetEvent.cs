namespace Content.Shared._Sunrise.Antags.Abductor;

/// <summary>
/// Позволяет перенаправить ближнюю атаку с проекции на её владельца.
/// </summary>
[ByRefEvent]
public record struct AbductorMeleeTargetEvent(EntityUid Target);
