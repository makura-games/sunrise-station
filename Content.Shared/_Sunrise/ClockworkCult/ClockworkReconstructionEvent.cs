using Robust.Shared.Map;

namespace Content.Shared._Sunrise.ClockworkCult;

/// <summary>
/// Общая серверная обработка целей базовой реконструкции Осколка и Сердца.
/// </summary>
public sealed class ClockworkReconstructionEvent(EntityCoordinates center, float radius, EntityUid source, float humanoidEmpEnergy = 50000f, TimeSpan? humanoidEmpDuration = null, TimeSpan? humanoidParalyzeDuration = null, bool convertMechs = false) : EntityEventArgs
{
    public readonly EntityCoordinates Center = center;
    public readonly float Radius = radius;
    public readonly EntityUid Source = source;
    public readonly bool ConvertMechs = convertMechs;
    public readonly float HumanoidEmpEnergy = humanoidEmpEnergy;
    public readonly TimeSpan HumanoidEmpDuration = humanoidEmpDuration ?? TimeSpan.FromSeconds(5);
    public readonly TimeSpan HumanoidParalyzeDuration = humanoidParalyzeDuration ?? TimeSpan.FromSeconds(5);
}
