using Content.Shared.EntityTable.EntitySelectors;
using Robust.Shared.Prototypes;

namespace Content.Server._Sunrise.WaveDefense;

/// <summary>
/// Волны мобов, от которых игроки защищают сущность. Запускает их <see cref="WaveDefenseSystem"/>.
/// </summary>
[Prototype]
public sealed partial class WaveDefensePrototype : IPrototype
{
    /// <inheritdoc/>
    [IdDataField]
    public string ID { get; private set; } = default!;

    /// <summary>
    /// Кто нападает. Каждый моб волны - отдельный бросок таблицы.
    /// </summary>
    [DataField(required: true)]
    public EntityTableSelector Mobs = default!;

    [DataField(required: true)]
    public int Waves;

    /// <summary>
    /// Размер волны для одного защитника.
    /// </summary>
    [DataField(required: true)]
    public int MobsPerWave;

    /// <summary>
    /// На какую долю волна больше за каждого следующего защитника.
    /// </summary>
    [DataField]
    public float ExtraPerDefender = 0.4f;

    /// <summary>
    /// Сколько нападающих может быть живо одновременно.
    /// </summary>
    [DataField]
    public int MaxAlive = 10;

    /// <summary>
    /// Время на подготовку до первой волны.
    /// </summary>
    [DataField]
    public TimeSpan StartDelay = TimeSpan.FromSeconds(5);

    /// <summary>
    /// Через сколько следующая волна приходит, даже если прошлая ещё жива.
    /// Моб может застрять в скале, и без срока оборона не закончилась бы никогда.
    /// </summary>
    [DataField]
    public TimeSpan WaveTimeout = TimeSpan.FromSeconds(40);

    /// <summary>
    /// Наименьшее расстояние от цели, на котором появляются мобы.
    /// </summary>
    [DataField]
    public float MinSpawnRange = 5f;

    /// <summary>
    /// Наибольшее расстояние от цели, на котором появляются мобы.
    /// </summary>
    [DataField]
    public float MaxSpawnRange = 7f;

    /// <summary>
    /// Ближе этого расстояния к игрокам мобы не появляются.
    /// </summary>
    [DataField]
    public float PlayerClearance = 3f;

    /// <summary>
    /// Эффект, который предупреждает, где сейчас появится моб.
    /// </summary>
    [DataField(required: true)]
    public EntProtoId SpawnEffect;

    /// <summary>
    /// Сколько проходит от предупреждения до появления моба.
    /// </summary>
    [DataField]
    public TimeSpan SpawnDelay = TimeSpan.FromSeconds(1.5);

    /// <summary>
    /// Мобы, которых увели от цели дальше, волну больше не задерживают.
    /// Если на этом расстоянии не осталось живых игроков, оборона провалена.
    /// </summary>
    [DataField]
    public float Leash = 20f;

    /// <summary>
    /// Насколько близко к цели нужно быть, чтобы считаться защитником.
    /// </summary>
    [DataField]
    public float ParticipantRange = 10f;
}
