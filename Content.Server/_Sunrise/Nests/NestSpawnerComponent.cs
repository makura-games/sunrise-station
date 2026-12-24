using Content.Shared.EntityTable.EntitySelectors;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Server._Sunrise.Nests;

/// <summary>
/// Гнездо, которое порождает мобов, пока рядом есть живые игроки.
/// </summary>
[RegisterComponent, AutoGenerateComponentPause, Access(typeof(NestSpawnerSystem))]
public sealed partial class NestSpawnerComponent : Component
{
    /// <summary>
    /// Кого порождает гнездо. За раз делается один бросок таблицы.
    /// </summary>
    [DataField(required: true)]
    public EntityTableSelector Table = default!;

    /// <summary>
    /// Сколько детей гнезда может быть живо одновременно.
    /// </summary>
    [DataField]
    public int MaxAlive = 3;

    /// <summary>
    /// Сколько проходит между появлением двух мобов.
    /// </summary>
    [DataField]
    public TimeSpan Interval = TimeSpan.FromSeconds(30);

    /// <summary>
    /// С какого расстояния гнездо замечает игроков.
    /// </summary>
    [DataField]
    public float ActivationRange = 15f;

    /// <summary>
    /// Наименьшее расстояние от гнезда до нового моба.
    /// </summary>
    [DataField]
    public float MinSpawnRange = 1f;

    /// <summary>
    /// Наибольшее расстояние от гнезда до нового моба.
    /// </summary>
    [DataField]
    public float MaxSpawnRange = 2f;

    /// <summary>
    /// Что остаётся на месте разрушенного гнезда.
    /// </summary>
    [DataField]
    public EntProtoId? Remains;

    /// <summary>
    /// Порождённые мобы. Мёртвые уходят из списка, когда гнездо готовится породить следующего.
    /// </summary>
    [ViewVariables]
    public List<EntityUid> Children = new();

    /// <summary>
    /// Когда гнездо попробует породить следующего моба.
    /// </summary>
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan NextSpawn;
}
