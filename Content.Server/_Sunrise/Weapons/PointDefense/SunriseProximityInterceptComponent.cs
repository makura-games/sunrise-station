using System.Numerics;
using Robust.Shared.Map;

namespace Content.Server._Sunrise.Weapons.PointDefense;

/// <summary>Параметры бесконтактного перехвата для летящего боеприпаса.</summary>
[RegisterComponent, Access(typeof(SunriseProximityInterceptSystem))]
public sealed partial class SunriseProximityInterceptComponent : Component
{
    [DataField] public float Radius = 0.3f;
    [DataField] public float CenterChance = 0.3f;
    [DataField] public float EdgeChance;
    [DataField] public bool DetonateOnProximity;
    public Vector2? PreviousPosition;
    public MapId PreviousMap;
    public HashSet<EntityUid>? Attempted;
}
