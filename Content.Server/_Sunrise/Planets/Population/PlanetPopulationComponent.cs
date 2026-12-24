using Content.Shared.EntityTable;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Server._Sunrise.Planets.Population;

/// <summary>
/// Животные, которые населяют поверхность планеты и возвращаются после опасных бурь. Вешается на карту планеты.
/// </summary>
[RegisterComponent, AutoGenerateComponentPause, Access(typeof(PlanetPopulationSystem))]
public sealed partial class PlanetPopulationComponent : Component
{
    /// <summary>
    /// Население по зонам из профиля планеты. В зонах, которых здесь нет, никто не появляется.
    /// </summary>
    [DataField(required: true)]
    public Dictionary<string, PlanetPopulationZone> Zones = new();

    /// <summary>
    /// Какая доля недостающих животных возвращается с каждой опасной бурей.
    /// </summary>
    [DataField]
    public float RefillShare = 0.3f;

    /// <summary>
    /// Сколько проходит между появлением двух животных.
    /// </summary>
    [DataField]
    public TimeSpan SpawnInterval = TimeSpan.FromSeconds(0.5);

    /// <summary>
    /// Ближе этого расстояния в тайлах к игроку никто не появляется.
    /// </summary>
    [DataField]
    public float PlayerDistance = 16f;

    /// <summary>
    /// Когда может появиться следующее животное.
    /// </summary>
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan NextSpawn;

    /// <summary>
    /// До какого расстояния от станции поверхность остаётся без новых животных.
    /// </summary>
    [DataField]
    public float SuppressedDistance;

    /// <summary>
    /// Когда животные снова смогут появляться возле станции.
    /// </summary>
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan SuppressedUntil;
}

/// <summary>
/// Население одной зоны планеты.
/// </summary>
[DataDefinition]
public sealed partial class PlanetPopulationZone
{
    /// <summary>
    /// Кто здесь водится. Каждое животное - отдельный бросок таблицы.
    /// </summary>
    [DataField(required: true)]
    public ProtoId<EntityTablePrototype> Table;

    /// <summary>
    /// Сколько животных может жить в зоне одновременно.
    /// </summary>
    [DataField(required: true)]
    public int Target;

    /// <summary>
    /// Наименьшее расстояние в тайлах от нового животного до остальных.
    /// </summary>
    [DataField(required: true)]
    public float Spacing;

    /// <summary>
    /// Живые животные этой зоны.
    /// </summary>
    [ViewVariables]
    public HashSet<EntityUid> Animals = new();

    /// <summary>
    /// Сколько животных ещё должно появиться.
    /// </summary>
    [ViewVariables]
    public int Pending;
}
