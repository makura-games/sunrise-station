using System.Numerics;
using Robust.Shared.Physics;

namespace Content.Shared._Sunrise.TimeDilation;

/// <summary>Множитель скорости и состояние тела, сохранённое перед полной остановкой.</summary>
[RegisterComponent]
public sealed partial class TimeDilatedPhysicsComponent : Component
{
    internal Vector2 LinearVelocity;
    internal float AngularVelocity;
    internal BodyType BodyType;
    internal float Multiplier = 1f;
}
