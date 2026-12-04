namespace Content.Shared._Sunrise.TimeDilation;

/// <summary>Независимые множители хода времени. Ноль останавливает соответствующее действие.</summary>
public readonly record struct TimeDilationModifiers(float Movement, float MeleeAttackRate, float ProjectileSpeed, float TimerSpeed = 1f)
{
    internal static readonly TimeDilationModifiers Normal = new(1f, 1f, 1f);

    internal static bool IsValid(float value) => float.IsFinite(value) && value is >= 0f and <= 1f;

    internal TimeDilationModifiers Min(TimeDilationModifiers other) => new(
        Math.Min(Movement, other.Movement),
        Math.Min(MeleeAttackRate, other.MeleeAttackRate),
        Math.Min(ProjectileSpeed, other.ProjectileSpeed),
        Math.Min(TimerSpeed, other.TimerSpeed));
}
