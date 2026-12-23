using Content.Shared.Damage;
using Content.Shared.DoAfter;
using Robust.Shared.Audio;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;
using Robust.Shared.Utility;

namespace Content.Shared._Sunrise.Schizophrenia;

/// <summary>
/// Компонент, вызывающий у персонажа слуховые и зрительные галлюцинации с нанесением урона мозгу.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class SchizophreniaComponent : Component
{
    /// <summary>
    /// Спрайт фантомной Теслы, летящей в игрока.
    /// </summary>
    [DataField]
    public SpriteSpecifier PhantomTeslaSprite = new SpriteSpecifier.Rsi(
        new ResPath("Structures/Power/Generation/Tesla/energy_ball.rsi"),
        "energy_ball");

    /// <summary>
    /// Звук разряда при столкновении фантомной Теслы с игроком.
    /// </summary>
    [DataField]
    public SoundSpecifier PhantomTeslaImpactSound = new SoundPathSpecifier("/Audio/Effects/Lightning/lightningshock.ogg");


    /// <summary>
    /// Минимальная дистанция появления фантомной Теслы от игрока (в тайлах).
    /// </summary>
    [DataField]
    public float MinTeslaSpawnRadius = 12f;

    /// <summary>
    /// Максимальная дистанция появления фантомной Теслы от игрока (в тайлах).
    /// </summary>
    [DataField]
    public float MaxTeslaSpawnRadius = 16f;

    /// <summary>
    /// Скорость полёта фантомной Теслы к центру игрока (в тайлах/сек).
    /// </summary>
    [DataField]
    public float PhantomTeslaSpeed = 9f;

    /// <summary>
    /// Максимальное время жизни фантомной Теслы (в секундах).
    /// </summary>
    [DataField]
    public float PhantomTeslaMaxDuration = 4f;
    /// <summary>
    /// Количество вариантов жутких названий и описаний для иконок-глаз в локализации.
    /// </summary>
    [DataField]
    public int EyeUiPhraseCount = 6;

    /// <summary>
    /// Нарастающий жуткий гул во время галлюцинации глаз в интерфейсе.
    /// </summary>
    [DataField]
    public SoundSpecifier EyeUiDroneSound = new SoundPathSpecifier("/Audio/_Sunrise/Effects/Schizophrenia/hum.ogg");

    /// <summary>
    /// Длительность плавного ухода виньетки за пределы экрана и затухания гула в конце (в секундах).
    /// </summary>
    [DataField]
    public float EyeUiFadeOutDuration = 1.5f;

    /// <summary>
    /// Интервал между приступами галлюцинаций (в секундах). По умолчанию 300 секунд (5 минут).
    /// </summary>
    [DataField]
    public float EpisodeInterval = 300f;

    /// <summary>
    /// Урон, наносимый персонажу при каждом приступе.
    /// </summary>
    [DataField(required: true)]
    public DamageSpecifier EpisodeDamage = new();

    /// <summary>
    /// Спрайт глаза, заменяющий иконки интерфейса при галлюцинации.
    /// </summary>
    [DataField]
    public SpriteSpecifier EyeUiSprite = new SpriteSpecifier.Texture(new ResPath("Interface/Actions/eyeopen.png"));

    /// <summary>
    /// Минимальная длительность подмены иконок интерфейса на глаз (в секундах).
    /// </summary>
    [DataField]
    public float MinEyeUiDuration = 8f;

    /// <summary>
    /// Максимальная длительность подмены иконок интерфейса на глаз (в секундах).
    /// </summary>
    [DataField]
    public float MaxEyeUiDuration = 15f;

    /// <summary>
    /// Количество вариантов фраз для ложной речи соседа в локализации.
    /// </summary>
    [DataField]
    public int SpeechPhraseCount = 15;

    /// <summary>
    /// Радиус поиска ближайшего персонажа для слуховой галлюцинации и фейкового самоубийства (в тайлах).
    /// </summary>
    [DataField]
    public float FakeSpeechRadius = 7f;

    /// <summary>
    /// Прототип пистолета для иллюзии самоубийства.
    /// </summary>
    [DataField]
    public EntProtoId FakeSuicideGunPrototype = "WeaponPistolMk58";

    /// <summary>
    /// Дистанция до игрока, на которой двойник-самоубийца останавливается перед выстрелом (в тайлах).
    /// </summary>
    [DataField]
    public float FakeSuicideStopDistance = 4f;

    /// <summary>
    /// Минимальная длительность иллюзии космоса (в секундах).
    /// </summary>
    [DataField]
    public float MinSpaceDuration = 7f;

    /// <summary>
    /// Максимальная длительность иллюзии космоса (в секундах).
    /// </summary>
    [DataField]
    public float MaxSpaceDuration = 12f;

    /// <summary>
    /// Минимальный радиус спавна агрессивных NPC вокруг цели (в тайлах).
    /// </summary>
    [DataField]
    public float MinAttackerSpawnRadius = 2.5f;

    /// <summary>
    /// Максимальный радиус спавна агрессивных NPC вокруг цели (в тайлах).
    /// </summary>
    [DataField]
    public float MaxAttackerSpawnRadius = 4.5f;

    /// <summary>
    /// Минимальная длительность существования нападающего фантома (в секундах).
    /// </summary>
    [DataField]
    public float MinAttackerDuration = 5f;

    /// <summary>
    /// Максимальная длительность существования нападающего фантома (в секундах).
    /// </summary>
    [DataField]
    public float MaxAttackerDuration = 8f;

    /// <summary>
    /// Вероятность спавна агрессивного двойника случайного живого игрока вместо обычного врага (от 0.0 до 1.0).
    /// </summary>
    [DataField]
    public float PlayerCloneAttackChance = 0.35f;

    /// <summary>
    /// Минимальный радиус спавна двойника при фейковом самоубийстве (в тайлах).
    /// </summary>
    [DataField]
    public float MinSuicideSpawnRadius = 8.5f;

    /// <summary>
    /// Максимальный радиус спавна двойника при фейковом самоубийстве (в тайлах).
    /// </summary>
    [DataField]
    public float MaxSuicideSpawnRadius = 11f;
    /// <summary>
    /// Задержка перед выстрелом двойника после появления (в секундах).
    /// </summary>
    [DataField]
    public float FakeSuicideShotDelay = 2f;

    /// <summary>
    /// Максимальное время ожидания, пока игрок обнаружит двойника-самоубийцу (в секундах).
    /// </summary>
    [DataField]
    public float FakeSuicideWaitTimeout = 25f;

    /// <summary>
    /// Время существования трупа двойника после выстрела (в секундах).
    /// </summary>
    [DataField]
    public float FakeSuicidePostShotDuration = 3.5f;

    /// <summary>
    /// Шанс произнесения фразы двойником перед самоубийством (от 0.0 до 1.0).
    /// </summary>
    [DataField]
    public float FakeSuicideSpeakChance = 0.3f;

    /// <summary>
    /// Количество вариантов фраз для фейкового самоубийства в локализации.
    /// </summary>
    [DataField]
    public int FakeSuicidePhraseCount = 5;

    /// <summary>
    /// Дистанция, на которой игрок видит двойника без преград и тот начинает идти (в тайлах).
    /// </summary>
    [DataField]
    public float FakeSuicideDetectRadius = 7.5f;

    /// <summary>
    /// Максимальная дистанция до игрока, на которой двойник-самоубийца произносит фразу перед выстрелом (в тайлах).
    /// </summary>
    [DataField]
    public float FakeSuicideSpeakRadius = 5f;

    /// <summary>
    /// Прототипы врагов, появляющихся на краю обзора.
    /// </summary>
    [DataField]
    public List<EntProtoId> EnemyPrototypes = new()
    {
        "MobHumanLoneNuclearOperative",
        "MobRatKing",
        "MobFleshJared",
        "MobFleshGolem",
        "MobCarp",
        "MobClownSpider"
    };

    /// <summary>
    /// Набор оружия ближнего боя, с которым спавнится враг.
    /// </summary>
    [DataField]
    public List<EntProtoId> EnemyWeapons = new()
    {
        "EnergySword",
        "CrowbarRed",
        "CombatKnife"
    };

    /// <summary>
    /// Прототипы мелких существ, бегущих на игрока (пауки, мыши).
    /// </summary>
    [DataField]
    public List<EntProtoId> CritterPrototypes = new()
    {
        "MobGiantSpiderAngry",
        "MobMouse",
        "MobRatServant"
    };

    /// <summary>
    /// Звук выстрела для иллюзии самоубийства.
    /// </summary>
    [DataField]
    public SoundSpecifier FakeGunshotSound = new SoundPathSpecifier("/Audio/Weapons/Guns/Gunshots/pistol.ogg");

    /// <summary>
    /// Звук шёпота при голосах в голове.
    /// </summary>
    [DataField]
    public SoundSpecifier? WhisperSound;

    /// <summary>
    /// Множитель скорости бега стремительного фантома (например, 2.5 = в 2.5 раза быстрее обычного бега).
    /// </summary>
    [DataField]
    public float RusherSpeedMultiplier = 2.5f;

    /// <summary>
    /// Максимальное время жизни стремительного фантома, если он не успел добежать до игрока (в секундах).
    /// </summary>
    [DataField]
    public float RusherMaxDuration = 5f;

    /// <summary>
    /// Время следующего приступа.
    /// </summary>
    [DataField]
    public TimeSpan NextEpisodeTime;

    /// <summary>
    /// Персональный бит маски видимости, выделенный этому игроку для изоляции его галлюцинаций.
    /// </summary>
    [DataField]
    public ushort PersonalVisibilityLayer;
}

/// <summary>
/// Типы галлюцинаций при шизофрении.
/// </summary>
[Serializable, NetSerializable]
public enum HallucinationType : byte
{
    SpaceTeleport,
    EnemyAppear,
    FakeSuicide,
    VoiceInHead,
    CritterAttack,
    FakeSpeech,
    EyeInterface,
    RusherPhantom,
    TeslaApproach
}

/// <summary>
/// Событие завершения таймера подготовки к фейковому самоубийству двойника.
/// </summary>
[Serializable, NetSerializable]
public sealed partial class FakeSuicideDoAfterEvent : SimpleDoAfterEvent;

/// <summary>
/// Сетевое событие, отправляемое с сервера конкретному клиенту для запуска галлюцинации.
/// </summary>
[Serializable, NetSerializable]
public sealed partial class SchizophreniaHallucinationEvent(
    HallucinationType type,
    NetEntity target,
    float duration = 0f,
    string? customText = null) : EntityEventArgs
{
    public HallucinationType Type = type;
    public NetEntity Target = target;
    public float Duration = duration;
    public string? CustomText = customText;
}


