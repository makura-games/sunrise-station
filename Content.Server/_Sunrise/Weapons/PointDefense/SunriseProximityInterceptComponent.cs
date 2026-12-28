using System.Numerics;
using Robust.Shared.Map;
using Content.Shared.Whitelist;

namespace Content.Server._Sunrise.Weapons.PointDefense;

/// <summary>Параметры бесконтактного перехвата для летящего боеприпаса.</summary>
[RegisterComponent, Access(typeof(SunriseProximityInterceptSystem))]
public sealed partial class SunriseProximityInterceptComponent : Component
{
    [DataField] public float Radius = 0.3f;
    [DataField] public float CenterChance = 0.3f;
    [DataField] public float EdgeChance;
    [DataField] public bool DetonateOnProximity;
    /// <summary>Цели с отдельным шансом перехвата, заданные тегами или компонентами.</summary>
    [DataField] public EntityWhitelist? PriorityTargets;
    /// <summary>Шанс перехвата целей из списка приоритетов.</summary>
    [DataField] public float PriorityChance;
    /// <summary>При подрыве проверять все цели в радиусе, а не только ближайшую.</summary>
    [DataField] public bool InterceptArea;
    public bool AreaIntercepted;
    public Vector2? PreviousPosition;
    public MapId PreviousMap;
    public HashSet<EntityUid>? Attempted;
}
