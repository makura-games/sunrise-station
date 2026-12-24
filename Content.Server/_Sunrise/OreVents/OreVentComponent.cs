using Content.Server._Sunrise.WaveDefense;
using Content.Shared._Sunrise.OreVents;
using Content.Shared.Mining;
using Content.Shared.Random;
using Robust.Shared.Audio;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Server._Sunrise.OreVents;

/// <summary>
/// Рудная жила. Её обследуют и удерживают, пока идёт бурение, а открытая жила сама складывает руду в ящик рядом.
/// </summary>
[RegisterComponent, AutoGenerateComponentPause, Access(typeof(OreVentSystem))]
public sealed partial class OreVentComponent : Component
{
    /// <summary>
    /// Кто нападает на машину, которая бурит жилу.
    /// </summary>
    [DataField(required: true)]
    public ProtoId<WaveDefensePrototype> Defense;

    /// <summary>
    /// Дрон, который прилетает по вызову со сканера. Если не указан, на жилу нужно поставить буровую.
    /// </summary>
    [DataField]
    public EntProtoId? Drone;

    /// <summary>
    /// Сколько занимает обследование жилы. Подготовка к бурению длится столько же.
    /// </summary>
    [DataField]
    public TimeSpan WorkTime = TimeSpan.FromSeconds(4);

    /// <summary>
    /// Сколько тикетов утилизаторов получает тот, кто обследовал жилу.
    /// </summary>
    [DataField]
    public int DiscoveryTickets = 20;

    /// <summary>
    /// Сколько тикетов утилизаторов получает каждый, кто удержал жилу.
    /// </summary>
    [DataField(required: true)]
    public int DefenseTickets;

    /// <summary>
    /// Сколько ждать новой попытки, если машину потеряли.
    /// </summary>
    [DataField]
    public TimeSpan RetryCooldown = TimeSpan.FromMinutes(3);

    /// <summary>
    /// Запас руд, общий для всех жил карты с этим прототипом. Вес - это число жил, которым достанется руда.
    /// </summary>
    [DataField(required: true)]
    public ProtoId<WeightedRandomOrePrototype> Pool;

    /// <summary>
    /// Как часто руда попадается среди остальных руд той же жилы.
    /// </summary>
    [DataField(required: true)]
    public ProtoId<WeightedRandomOrePrototype> Yield;

    /// <summary>
    /// Сколько разных руд в жиле.
    /// </summary>
    [DataField]
    public int OreKinds = 4;

    /// <summary>
    /// Как часто открытая жила выдаёт руду.
    /// </summary>
    [DataField]
    public TimeSpan OutputInterval = TimeSpan.FromSeconds(30);

    /// <summary>
    /// Сколько руды жила выдаёт за один раз.
    /// </summary>
    [DataField(required: true)]
    public int OutputAmount;

    /// <summary>
    /// Ящик, который появляется рядом с открытой жилой.
    /// </summary>
    [DataField(required: true)]
    public EntProtoId Box;

    /// <summary>
    /// На каком расстоянии от жилы ящики наполняются рудой.
    /// </summary>
    [DataField]
    public float BoxRange = 2.5f;

    /// <summary>
    /// Цвет метки на картах станции, пока жилу не удержали.
    /// </summary>
    [DataField]
    public Color DiscoveredColor = Color.FromHex("#E0A040");

    /// <summary>
    /// Цвет метки на картах станции, когда жила уже выдаёт руду.
    /// </summary>
    [DataField]
    public Color TappedColor = Color.FromHex("#6FBF73");

    /// <summary>
    /// Объявление для всех на карте, когда началось бурение.
    /// </summary>
    [DataField]
    public LocId? StartMessage;

    /// <summary>
    /// Объявление для всех на карте, когда жилу удержали.
    /// </summary>
    [DataField]
    public LocId? TappedMessage;

    /// <summary>
    /// Звук рядом с жилой, когда её обследовали.
    /// </summary>
    [DataField]
    public SoundSpecifier? DiscoverSound;

    /// <summary>
    /// Звук рядом с жилой, когда началось бурение.
    /// </summary>
    [DataField]
    public SoundSpecifier? StartSound;

    /// <summary>
    /// Звук рядом с жилой, когда её удержали.
    /// </summary>
    [DataField]
    public SoundSpecifier? TappedSound;

    [ViewVariables]
    public OreVentState State;

    /// <summary>
    /// Руды этой жилы и то, как часто попадается каждая.
    /// </summary>
    [ViewVariables]
    public Dictionary<ProtoId<OrePrototype>, float> Ores = new();

    /// <summary>
    /// Когда жилу снова можно бурить после неудачи.
    /// </summary>
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan NextAttempt;

    /// <summary>
    /// Когда жила выдаст следующую порцию руды.
    /// </summary>
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan NextOutput;
}
