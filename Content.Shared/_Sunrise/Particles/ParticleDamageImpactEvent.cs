using System.Numerics;

namespace Content.Shared._Sunrise.Particles;

/// <summary>
/// Сообщает цели точную точку контакта перед нанесением урона.
/// Частицы появятся в ней, только если урон в этом же тике действительно пройдёт.
/// </summary>
[ByRefEvent]
public readonly record struct ParticleDamageImpactEvent(
    EntityUid Origin,
    Vector2 WorldPosition,
    Vector2 Movement);
