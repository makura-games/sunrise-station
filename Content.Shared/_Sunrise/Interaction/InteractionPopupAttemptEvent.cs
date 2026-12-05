namespace Content.Shared._Sunrise.Interaction;

/// <summary>
/// Попытка воспроизвести реакцию на взаимодействие с сущностью.
/// </summary>
[ByRefEvent]
public record struct InteractionPopupAttemptEvent(EntityUid User, bool Cancelled = false);
