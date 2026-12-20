using System.Numerics;

namespace Content.Shared._Sunrise.TimeDilation;

/// <summary>Круглая область, меняющая скорость летящего импульса hitscan.</summary>
public readonly record struct TimeDilationField(Vector2 Center, float Radius, float ProjectileSpeed);
