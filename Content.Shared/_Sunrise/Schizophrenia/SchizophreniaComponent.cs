using Content.Shared.Damage;
using Content.Shared.DoAfter;
using Robust.Shared.Audio;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared._Sunrise.Schizophrenia;

/// <summary>
/// Компонент, вызывающий у персонажа слуховые и зрительные галлюцинации с нанесением урона мозгу.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class SchizophreniaComponent : Component
{
    /// <summary>
    /// Минимальный интервал между обычными приступами (в секундах).
    /// </summary>
    [DataField]
    public float MinInterval = 45f;

    /// <summary>
    /// Максимальный интервал между обычными приступами (в секундах).
    /// </summary>
    [DataField]
    public float MaxInterval = 120f;

    /// <summary>
    /// Урон, наносимый персонажу при каждом приступе.
    /// </summary>
    [DataField(required: true)]
    public DamageSpecifier EpisodeDamage = new();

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
    /// Интервал проверки иллюзии космоса (в секундах).
    /// </summary>
    [DataField]
    public float SpaceCheckInterval = 300f;

    /// <summary>
    /// Базовый шанс срабатывания иллюзии космоса (от 0.0 до 1.0).
    /// </summary>
    [DataField]
    public float SpaceIllusionChance = 0.25f;

    /// <summary>
    /// Прототип пистолета для иллюзии самоубийства.
    /// </summary>
    [DataField]
    public EntProtoId FakeSuicideGunPrototype = "WeaponPistolMk58";

    /// <summary>
    /// Количество неудачных попыток подряд, после которого следующая сработает со 100% шансом.
    /// </summary>
    [DataField]
    public int MaxSpaceFailedAttempts = 5;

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
    /// Минимальный радиус спавна двойника при фейковом самоубийстве (в тайлах, за пределами экрана).
    /// </summary>
    [DataField]
    public float MinSuicideSpawnRadius = 8.5f;

    /// <summary>
    /// Максимальный радиус спавна двойника при фейковом самоубийстве (в тайлах, за пределами экрана).
    /// </summary>
    [DataField]
    public float MaxSuicideSpawnRadius = 11f;

    /// <summary>
    /// Дистанция до игрока, на которой двойник-самоубийца останавливается перед выстрелом (в тайлах).
    /// </summary>
    [DataField]
    public float FakeSuicideStopDistance = 2.5f;

    /// <summary>
    /// Общая длительность существования двойника при фейковом самоубийстве (в секундах).
    /// </summary>
    [DataField]
    public float FakeSuicideDuration = 8f;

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
    /// Расстояние, которое двойник проходит по прямой линии после обнаружения перед выстрелом (в тайлах).
    /// </summary>
    [DataField]
    public float FakeSuicideWalkDistance = 3.5f;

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
        "MobSkeletonAngry",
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
    /// Прототип лужи крови для иллюзии самоубийства.
    /// </summary>
    [DataField]
    public EntProtoId BloodPuddlePrototype = "PuddleBlood";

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
    /// Время следующего обычного приступа.
    /// </summary>
    [DataField]
    public TimeSpan NextEpisodeTime;

    /// <summary>
    /// Время следующей проверки иллюзии космоса.
    /// </summary>
    [DataField]
    public TimeSpan NextSpaceCheckTime;

    /// <summary>
    /// Счётчик неудачных попыток срабатывания иллюзии космоса.
    /// </summary>
    [DataField]
    public int SpaceFailedAttempts;

    /// <summary>
    /// Персональный бит маски видимости (VisibilityComponent), выделенный этому игроку для изоляции его галлюцинаций от других шизофреников.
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
    FakeSpeech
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
