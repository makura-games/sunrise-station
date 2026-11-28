using Robust.Shared.Map;

namespace Content.Shared._Sunrise.ClockworkCult;

/// <summary>
/// Общая серверная обработка целей базовой реконструкции Осколка и Сердца.
/// </summary>
public sealed class ClockworkReconstructionEvent(EntityCoordinates center, float radius, EntityUid source) : EntityEventArgs
{
    public readonly EntityCoordinates Center = center;
    public readonly float Radius = radius;
    public readonly EntityUid Source = source;
}
