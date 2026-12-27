using System.Numerics;
using Robust.Shared.Map;

namespace Content.Server._Sunrise.Weapons.PointDefense;

/// <summary>Обозначает метеор или снаряд как цель противометеоритной обороны.</summary>
[RegisterComponent]
public sealed partial class SunrisePDTargetComponent : Component
{
    public Vector2? PreviousPosition;
    public MapId PreviousMap;
}
