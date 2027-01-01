using Content.Shared._Sunrise.TTS;
using Content.Shared.Alert;
using Content.Shared.Chat.Prototypes;
using Content.Shared.FixedPoint;
using Content.Shared.Nutrition;
using Robust.Shared.Audio;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;
using Robust.Shared.Utility;

namespace Content.Shared._Sunrise.Schizophrenia;

/// <summary>
/// Компонент, вызывающий у персонажа слуховые и зрительные галлюцинации с нанесением урона мозгу.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState, AutoGenerateComponentPause]
public sealed partial class SchizophreniaComponent : Component
{
    #region Стадии тяжести и лечение (Маннитол)

    /// <summary>
    /// Идентификатор кумулятивного статус-эффекта, подавляющего симптомы шизофрении.
    /// </summary>
    [DataField, AutoNetworkedField]
    public EntProtoId SuppressionStatusEffect = "SunriseStatusEffectSchizophreniaSuppression";

    /// <summary>
    /// Максимальное время накопления защиты от лекарства (в секундах).
    /// </summary>
    [DataField]
    public float MaxSuppressionDuration = 2400f;

    /// <summary>
    /// Множитель прироста времени защиты от лекарства на 4-й стадии (например, 0.166 = +10 сек вместо +60 сек).
    /// </summary>
    [DataField]
    public float Stage4SuppressionGainMultiplier = 0.167f;

    /// <summary>
    /// Предыдущее время окончания статус-эффекта защиты (для расчёта прироста на 4-й стадии).
    /// </summary>
    [AutoPausedField]
    public TimeSpan LastSuppressionEndTime;

    /// <summary>
    /// Прототип индикатора (Alert) в интерфейсе, отображающий текущую стадию шизофрении.
    /// </summary>
    [DataField]
    public ProtoId<AlertPrototype> SeverityAlert = "SchizophreniaSeverity";

    /// <summary>
    /// Текущая стадия тяжести симптомов (от 0 до 4).
    /// </summary>
    [DataField, AutoNetworkedField]
    public short SeverityStage;

    /// <summary>
    /// Максимальная стадия тяжести симптомов.
    /// </summary>
    [DataField]
    public short MaxSeverityStage = 4;

    /// <summary>
    /// Интервалы перехода на следующую стадию без лечения (в секундах): 0->1, 1->2, 2->3, 3->4.
    /// </summary>
    [DataField]
    public List<float> StageProgressionIntervals = new()
    {
        480f,  // 0 -> 1 (8 минут)
        900f,  // 1 -> 2 (15 минут)
        1500f, // 2 -> 3 (25 минут)
        2100f  // 3 -> 4 (35 минут)
    };



    /// <summary>
    /// Дополнительная отсрочка перехода на следующую стадию при приёме лекарства на 2–3 стадиях (в секундах). По умолчанию 20 минут.
    /// </summary>
    [DataField]
    public float LateStageProgressionDelay = 1200f;

    /// <summary>
    /// Множитель интервалов между приступами на 4-й (критической) стадии тяжести.
    /// </summary>
    [DataField]
    public float Stage4IntervalMultiplier = 0.65f;

    /// <summary>
    /// Количество разрядов дефибриллятором во сне, необходимое для сброса 4-й стадии до 0-й.
    /// </summary>
    [DataField]
    public int EctShocksRequired = 3;

    /// <summary>
    /// Текущее количество проведённых разрядов электросудорожной терапии на 4-й стадии.
    /// </summary>
    [DataField]
    public int EctShocksApplied;

    /// <summary>
    /// Минимальный интервал между случайными попапами/бормотанием для окружающих на 4-й стадии (в секундах).
    /// </summary>
    [DataField]
    public float MinSocialSymptomInterval = 180f;

    /// <summary>
    /// Максимальный интервал между случайными попапами/бормотанием для окружающих на 4-й стадии (в секундах).
    /// </summary>
    [DataField]
    public float MaxSocialSymptomInterval = 300f;

    /// <summary>
    /// Количество вариантов текста для попапов на 4-й стадии в локализации.
    /// </summary>
    [DataField]
    public int SocialSymptomPhraseCount = 6;

    /// <summary>
    /// Время следующего повышения стадии без лечения.
    /// </summary>
    [DataField, AutoPausedField]
    public TimeSpan NextStageIncreaseTime;


    /// <summary>
    /// Время следующего случайного попапа для окружающих на 4-й стадии.
    /// </summary>
    [DataField, AutoPausedField]
    public TimeSpan NextSocialSymptomTime;

    /// <summary>
    /// Интервал снижения стадии на 1 при наличии лекарства в крови (в секундах).
    /// </summary>
    [DataField]
    public float TreatmentStepInterval = 5f;

    /// <summary>
    /// Время следующего снижения стадии под действием лекарства.
    /// </summary>
    [DataField]
    public TimeSpan NextTreatmentTickTime;

    #endregion

    #region Общие настройки приступов и тиров

    /// <summary>
    /// Начальная задержка перед первым запуском лёгких галлюцинаций при получении компонента (в секундах).
    /// </summary>
    [DataField]
    public float InitialGracePeriod = 180f;

    /// <summary>
    /// Интервал проверки лёгких галлюцинаций (в секундах). По умолчанию 300 секунд (5 минут).
    /// </summary>
    [DataField]
    public float LightEpisodeInterval = 300f;

    /// <summary>
    /// Вероятность срабатывания лёгкой галлюцинации при наступлении таймера (от 0.0 до 1.0).
    /// </summary>
    [DataField]
    public float LightEpisodeChance = 0.85f;

    /// <summary>
    /// Интервал проверки средних галлюцинаций (в секундах). По умолчанию 900 секунд (15 минут).
    /// </summary>
    [DataField]
    public float MediumEpisodeInterval = 900f;

    /// <summary>
    /// Вероятность срабатывания средней галлюцинации при наступлении таймера (от 0.0 до 1.0).
    /// </summary>
    [DataField]
    public float MediumEpisodeChance = 0.8f;

    /// <summary>
    /// Интервал проверки тяжёлых галлюцинаций (в секундах). По умолчанию 1800 секунд (30 минут).
    /// </summary>
    [DataField]
    public float HeavyEpisodeInterval = 1800f;

    /// <summary>
    /// Вероятность срабатывания тяжёлой галлюцинации при наступлении таймера (от 0.0 до 1.0).
    /// </summary>
    [DataField]
    public float HeavyEpisodeChance = 0.5f;

    /// <summary>
    /// Вероятность выбора иллюзии космоса в пуле лёгких галлюцинаций (от 0.0 до 1.0). Срабатывает не более одного раза за раунд.
    /// </summary>
    [DataField]
    public float SpaceHallucinationWeightChance = 0.25f;

    /// <summary>
    /// Задержка повторной проверки, если в момент срабатывания таймера у игрока уже активна другая галлюцинация (в секундах).
    /// </summary>
    [DataField]
    public float OverlapRetryDelay = 15f;

    /// <summary>
    /// Время следующей проверки лёгких галлюцинаций.
    /// </summary>
    [DataField, AutoPausedField]
    public TimeSpan NextLightEpisodeTime;

    /// <summary>
    /// Время следующей проверки средних галлюцинаций.
    /// </summary>
    [DataField, AutoPausedField]
    public TimeSpan NextMediumEpisodeTime;

    /// <summary>
    /// Время следующей проверки тяжёлых галлюцинаций.
    /// </summary>
    [DataField, AutoPausedField]
    public TimeSpan NextHeavyEpisodeTime;

    /// <summary>
    /// Время, до которого текущая активная галлюцинация блокирует запуск новых.
    /// </summary>
    [DataField, AutoPausedField]
    public TimeSpan ActiveHallucinationEndTime;

    /// <summary>
    /// Список одноразовых типов галлюцинаций, которые уже сработали у этого персонажа в текущем раунде.
    /// </summary>
    [DataField]
    public HashSet<HallucinationType> TriggeredOneTimeEvents = new();

    /// <summary>
    /// Номера вариантов «пощекотания мозга» (1–3), которые уже сработали в текущем раунде.
    /// </summary>
    [DataField]
    public HashSet<int> UsedBrainTickleVariants = new();

    /// <summary>
    /// Персональный бит маски видимости, выделенный этому игроку для изоляции его галлюцинаций.
    /// </summary>
    [DataField]
    public ushort PersonalVisibilityLayer;

    #endregion

    #region Голоса в голове и ложная речь

    /// <summary>
    /// Вероятность того, что голос в голове назовёт имя ближайшего игрока и прикажет его убить, если кто-то есть рядом (от 0.0 до 1.0).
    /// </summary>
    [DataField]
    public float VoiceKillTargetChance = 0.45f;

    /// <summary>
    /// Количество вариантов фраз голоса в голове с призывом убить ближайшего игрока в локализации.
    /// </summary>
    [DataField]
    public int VoiceKillPhraseCount = 3;

    /// <summary>
    /// Звук шёпота при голосах в голове.
    /// </summary>
    [DataField]
    public SoundSpecifier? WhisperSound;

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
    /// Количество тематических списков фраз для подмены сообщений других игроков.
    /// </summary>
    [DataField]
    public int SpeechReplaceListCount = 3;

    /// <summary>
    /// Количество фраз в каждом списке подмены сообщений.
    /// </summary>
    [DataField]
    public int SpeechReplacePhrasesPerList = 7;

    /// <summary>
    /// Длительность подмены сообщений других игроков в чате после срабатывания (в секундах).
    /// </summary>
    [DataField]
    public float SpeechReplaceDuration = 15f;

    /// <summary>
    /// Минимальный кулдаун между срабатываниями подмены речи окружающих (в секундах). По умолчанию 600 секунд (10 минут).
    /// </summary>
    [DataField]
    public float SpeechReplaceCooldown = 600f;

    /// <summary>
    /// Вероятность запуска подмены речи при получении сообщения от другого игрока, когда кулдаун готов (от 0.0 до 1.0).
    /// </summary>
    [DataField]
    public float SpeechReplaceChance = 0.25f;

    #endregion

    #region Шлюз и шаги за стеной

    /// <summary>
    /// Радиус отсутствия других игроков, при котором может сработать галлюцинация шлюза и шагов за стеной (в тайлах).
    /// </summary>
    [DataField]
    public float EmptyAreaRadius = 12f;

    /// <summary>
    /// Звук открытия шлюза за стеной.
    /// </summary>
    [DataField]
    public SoundSpecifier PhantomAirlockSound = new SoundPathSpecifier("/Audio/Machines/airlock_open.ogg");

    /// <summary>
    /// Запасной звук шагов за стеной после открытия шлюза.
    /// </summary>
    [DataField]
    public SoundSpecifier PhantomFootstepSound = new SoundCollectionSpecifier("FootstepPlating");

    /// <summary>
    /// Количество шагов за стеной после звука открытия шлюза.
    /// </summary>
    [DataField]
    public int PhantomStepCount = 5;

    /// <summary>
    /// Интервал между шагами за стеной (в секундах).
    /// </summary>
    [DataField]
    public float PhantomStepInterval = 0.32f;

    #endregion
    #region Иллюзия космоса и глаз в интерфейсе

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
    /// Спрайт глаза, заменяющий иконки интерфейса при галлюцинации.
    /// </summary>
    [DataField]
    public SpriteSpecifier EyeUiSprite = new SpriteSpecifier.Texture(new ResPath("Interface/Actions/eyeopen.png"));

    /// <summary>
    /// Нарастающий жуткий гул во время галлюцинации глаз в интерфейсе.
    /// </summary>
    [DataField]
    public SoundSpecifier EyeUiDroneSound = new SoundPathSpecifier("/Audio/_Sunrise/Effects/Schizophrenia/hum.ogg");

    /// <summary>
    /// Количество вариантов жутких названий и описаний для иконок-глаз в локализации.
    /// </summary>
    [DataField]
    public int EyeUiPhraseCount = 6;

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
    /// Длительность плавного ухода виньетки за пределы экрана и затухания гула в конце (в секундах).
    /// </summary>
    [DataField]
    public float EyeUiFadeOutDuration = 1.5f;

    #endregion

    #region Экранные фильтры («Пощекотать мозг»)

    /// <summary>
    /// Звук первого психотического фильтра (длительность 8 секунд).
    /// </summary>
    [DataField]
    public SoundSpecifier BrainTickle1Sound = new SoundPathSpecifier("/Audio/_Sunrise/Effects/Schizophrenia/braintickle1.ogg");

    /// <summary>
    /// Длительность первого психотического фильтра (в секундах).
    /// </summary>
    [DataField]
    public float BrainTickle1Duration = 8f;

    /// <summary>
    /// Интервал между криками и плачем во время четвёртого варианта щекотки мозга (в секундах).
    /// </summary>
    [DataField]
    public float BrainTickle4EmoteInterval = 2f;

    /// <summary>
    /// Список эмоутов (крик, плач), которые персонаж издаёт во время четвёртого варианта щекотки мозга.
    /// </summary>
    [DataField]
    public List<ProtoId<EmotePrototype>> BrainTickle4Emotes = ["Scream", "Crying"];

    /// <summary>
    /// Звук второго психотического фильтра (длительность 8 секунд).
    /// </summary>
    [DataField]
    public SoundSpecifier BrainTickle2Sound = new SoundPathSpecifier("/Audio/_Sunrise/Effects/Schizophrenia/braintickle2.ogg");

    /// <summary>
    /// Длительность второго психотического фильтра (в секундах).
    /// </summary>
    [DataField]
    public float BrainTickle2Duration = 8f;

    /// <summary>
    /// Звук третьего психотического фильтра (длительность 10 секунд).
    /// </summary>
    [DataField]
    public SoundSpecifier BrainTickle3Sound = new SoundPathSpecifier("/Audio/_Sunrise/Effects/Schizophrenia/braintickle3.ogg");

    /// <summary>
    /// Длительность третьего психотического фильтра (в секундах).
    /// </summary>
    [DataField]
    public float BrainTickle3Duration = 10f;

    /// <summary>
    /// Звук четвёртого психотического фильтра (использует визуальный эффект первого).
    /// </summary>
    [DataField]
    public SoundSpecifier BrainTickle4Sound = new SoundPathSpecifier("/Audio/_Sunrise/Effects/Schizophrenia/braintickle4.ogg");

    /// <summary>
    /// Длительность четвёртого психотического фильтра (в секундах).
    /// </summary>
    [DataField]
    public float BrainTickle4Duration = 12f;

    /// <summary>
    /// Длительность стана и падения на пол при четвёртом психотическом фильтре (в секундах).
    /// </summary>
    [DataField]
    public float BrainTickle4StunDuration = 12f;



    #endregion

    #region Чёрный силуэт (Преследователь)

    /// <summary>
    /// Длительность первой фазы вступления со звуком <see cref="ShadowStalkerInitialSound"/> (в секундах).
    /// </summary>
    [DataField]
    public float ShadowStalkerInitialDuration = 15f;

    /// <summary>
    /// Дополнительная пауза тишины после <see cref="ShadowStalkerInitialSound"/> перед появлением силуэта и запуском погони (в секундах).
    /// </summary>
    [DataField]
    public float ShadowStalkerSilenceDelay = 3f;

    /// <summary>
    /// Длительность погони чёрного силуэта после его появления (в секундах).
    /// </summary>
    [DataField]
    public float ShadowStalkerChaseDuration = 15f;

    /// <summary>
    /// Длительность плавного ухода виньетки и музыки в конце погони при успешном побеге (в секундах).
    /// </summary>
    [DataField]
    public float ShadowStalkerFadeOutDuration = 1.5f;

    /// <summary>
    /// На сколько тайлов/сек скорость чёрного силуэта меньше скорости бега цели.
    /// </summary>
    [DataField]
    public float ShadowStalkerSpeedOffset = 0.02f;

    /// <summary>
    /// Минимальный радиус спавна чёрного силуэта от игрока (в тайлах, на краю обзора).
    /// </summary>
    [DataField]
    public float MinShadowStalkerSpawnRadius = 6f;

    /// <summary>
    /// Максимальный радиус спавна чёрного силуэта от игрока (в тайлах, за пределами прямой видимости).
    /// </summary>
    [DataField]
    public float MaxShadowStalkerSpawnRadius = 8f;

    /// <summary>
    /// Радиус, в котором все живые люди становятся невидимыми для игрока во время ивента (в тайлах).
    /// </summary>
    [DataField]
    public float ShadowStalkerHideRadius = 20f;

    /// <summary>
    /// Дистанция касания, на которой чёрный силуэт ловит игрока (в тайлах).
    /// </summary>
    [DataField]
    public float ShadowStalkerCatchDistance = 0.9f;

    /// <summary>
    /// Урон стаминой при поимке чёрным силуэтом (вводит в стамина-крит).
    /// </summary>
    [DataField]
    public float ShadowStalkerStaminaDamage = 150f;

    /// <summary>
    /// Длительность эффекта «зависшего и дёргающегося экрана» при поимке (в секундах).
    /// </summary>
    [DataField]
    public float ShadowStalkerCrashDuration = 1f;

    /// <summary>
    /// Эмоут крика, срабатывающий при поимке чёрным силуэтом.
    /// </summary>
    [DataField]
    public ProtoId<EmotePrototype> ShadowStalkerScreamEmote = "Scream";

    /// <summary>
    /// Звук первой фазы вступления (длительностью <see cref="ShadowStalkerInitialDuration"/>).
    /// </summary>
    [DataField]
    public SoundSpecifier? ShadowStalkerInitialSound = new SoundPathSpecifier("/Audio/_Sunrise/Effects/Schizophrenia/initial.ogg");

    /// <summary>
    /// Музыка/звук погони, включающийся при появлении чёрного силуэта.
    /// </summary>
    [DataField]
    public SoundSpecifier? ShadowStalkerChaseSound = new SoundPathSpecifier("/Audio/_Sunrise/Effects/Schizophrenia/chase.ogg");


    /// <summary>
    /// Звук поимки и «краша», проигрываемый в течение <see cref="ShadowStalkerCrashDuration"/> при касании силуэта.
    /// </summary>
    [DataField]
    public SoundSpecifier? ShadowStalkerCrashSound = new SoundPathSpecifier("/Audio/_Sunrise/Effects/Schizophrenia/caught.ogg");

    #endregion

    #region Одинаковые лица окружающих (Синдром Капгра)

    /// <summary>
    /// Звук, проигрываемый игроку при запуске галлюцинации одинаковых лиц.
    /// </summary>
    [DataField]
    public SoundSpecifier? SameFaceSound = new SoundPathSpecifier("/Audio/_Sunrise/Effects/Schizophrenia/suddenoneman.ogg");


    /// <summary>
    /// Минимальная длительность галлюцинации подмены окружающих людей на одного случайного члена экипажа (в секундах).
    /// </summary>
    [DataField]
    public float MinSameFaceDuration = 15f;

    /// <summary>
    /// Максимальная длительность галлюцинации подмены окружающих людей на одного случайного члена экипажа (в секундах).
    /// </summary>
    [DataField]
    public float MaxSameFaceDuration = 25f;

    /// <summary>
    /// Радиус вокруг игрока, в пределах которого окружающие люди подменяются на одного персонажа (в тайлах).
    /// </summary>
    [DataField]
    public float SameFaceRadius = 20f;

    /// <summary>
    /// Время окончания текущей галлюцинации одинаковых лиц (используется на сервере для подмены TTS).
    /// </summary>
    [DataField, AutoPausedField]
    public TimeSpan SameFaceEndTime;

    /// <summary>
    /// Вероятность того, что при достижении <see cref="SameFaceMonsterStage"/> все окружающие превратятся в одинаковых монстров вместо члена экипажа (от 0.0 до 1.0).
    /// </summary>
    [DataField]
    public float SameFaceMonsterChance = 0.5f;

    /// <summary>
    /// Прототип голоса TTS выбранного шаблона на время действия галлюцинации одинаковых лиц.
    /// </summary>
    [DataField]
    public ProtoId<TTSVoicePrototype>? SameFaceVoiceId;

    #endregion

    #region Летящая Тесла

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

    #endregion

    #region Нападающие фантомы, существа и бегун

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
    /// Множитель скорости бега стремительного фантома (например, 2.5 = в 2.5 раза быстрее обычного бега).
    /// </summary>
    [DataField]
    public float RusherSpeedMultiplier = 2.8f;

    /// <summary>
    /// Максимальное время жизни стремительного фантома, если он не успел добежать до игрока (в секундах).
    /// </summary>
    [DataField]
    public float RusherMaxDuration = 5f;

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

    #endregion

    #region Фейковое самоубийство двойника

    /// <summary>
    /// Прототип пистолета для иллюзии самоубийства.
    /// </summary>
    [DataField]
    public EntProtoId FakeSuicideGunPrototype = "WeaponPistolMk58";

    /// <summary>
    /// Длительность резкого сужения тёмной виньетки к центру экрана в момент выстрела двойника (в секундах).
    /// </summary>
    [DataField]
    public float FakeSuicideVignetteInDuration = 0.25f;

    /// <summary>
    /// Длительность плавного отступления тёмной виньетки к краям экрана после выстрела двойника (в секундах).
    /// </summary>
    [DataField]
    public float FakeSuicideVignetteDuration = 6f;

    /// <summary>
    /// Звук выстрела для иллюзии самоубийства.
    /// </summary>
    [DataField]
    public SoundSpecifier FakeGunshotSound = new SoundPathSpecifier("/Audio/_Sunrise/Effects/Schizophrenia/gunshot.ogg");
    /// <summary>
    /// Звук контузии и звона в ушах, проигрываемый сразу после выстрела двойника.
    /// </summary>
    [DataField]
    public SoundSpecifier FakeSuicideShockedSound = new SoundPathSpecifier("/Audio/_Sunrise/Effects/Schizophrenia/shocked.ogg");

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
    /// Дистанция, на которой игрок видит двойника без преград и тот начинает идти (в тайлах).
    /// </summary>
    [DataField]
    public float FakeSuicideDetectRadius = 7.5f;

    /// <summary>
    /// Дистанция до игрока, на которой двойник-самоубийца останавливается перед выстрелом (в тайлах).
    /// </summary>
    [DataField]
    public float FakeSuicideStopDistance = 4f;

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
    /// Максимальная дистанция до игрока, на которой двойник-самоубийца произносит фразу перед выстрелом (в тайлах).
    /// </summary>
    [DataField]
    public float FakeSuicideSpeakRadius = 5f;

    /// <summary>
    /// Количество вариантов фраз для фейкового самоубийства в локализации.
    /// </summary>
    [DataField]
    public int FakeSuicidePhraseCount = 5;

    #endregion

    #region Похищение культистами во сне

    /// <summary>
    /// Флаг активного процесса запуска похищения культистами (защита от рекурсии при засыпании).
    /// </summary>
    public bool IsSpawningCultistAbduction;

    /// <summary>
    /// Исходный порог пробуждения от урона до начала галлюцинации с культистами.
    /// </summary>
    public FixedPoint2? SavedWakeThreshold;

    /// <summary>
    /// Находился ли персонаж во сне до начала похищения культистами.
    /// </summary>
    [DataField]
    public bool WasSleepingBeforeAbduction;


    /// <summary>
    /// Кулдаун между проверками галлюцинации с культистами при засыпании, если шанс не сработал (в секундах). По умолчанию 300 секунд (5 минут).
    /// </summary>
    [DataField]
    public float CultistAbductionCooldown = 300f;

    /// <summary>
    /// Время следующей доступной проверки галлюцинации с культистами при засыпании.
    /// </summary>
    [DataField, AutoPausedField]
    public TimeSpan NextCultistAbductionCheckTime;

    /// <summary>
    /// Минимальная стадия шизофрении, с которой при засыпании может начаться галлюцинация с культистами.
    /// </summary>
    [DataField]
    public short CultistAbductionMinStage = 3;

    /// <summary>
    /// Вероятность запуска галлюцинации с культистами при засыпании на 3+ стадии (от 0.0 до 1.0).
    /// </summary>
    [DataField]
    public float CultistAbductionChance = 0.2f;

    /// <summary>
    /// Длительность галлюцинации с культистами, в течение которой игрок не может проснуться (в секундах).
    /// </summary>
    [DataField]
    public float CultistAbductionDuration = 7f;

    /// <summary>
    /// Количество фантомных культистов, появляющихся вокруг спящего игрока.
    /// </summary>
    [DataField]
    public int CultistCount = 4;

    /// <summary>
    /// Минимальный радиус появления культистов вокруг спящего игрока (в тайлах).
    /// </summary>
    [DataField]
    public float MinCultistSpawnRadius = 1.5f;

    /// <summary>
    /// Максимальный радиус появления культистов вокруг спящего игрока (в тайлах).
    /// </summary>
    [DataField]
    public float MaxCultistSpawnRadius = 2.5f;

    /// <summary>
    /// Скорость медленного приближения ведущего культиста к игроку (в тайлах/сек).
    /// </summary>
    [DataField]
    public float CultistApproachSpeed = 0.30f;

    /// <summary>
    /// Прототип робы культиста.
    /// </summary>
    [DataField]
    public EntProtoId CultistRobePrototype = "ClothingOuterRobesCult";

    /// <summary>
    /// Прототип капюшона культиста.
    /// </summary>
    [DataField]
    public EntProtoId CultistHoodPrototype = "ClothingHeadHatHoodCulthood";

    /// <summary>
    /// Прототип обуви культиста.
    /// </summary>
    [DataField]
    public EntProtoId CultistShoesPrototype = "ClothingShoesCult";

    /// <summary>
    /// Музыка, проигрываемая игроку во время галлюцинации с культистами.
    /// </summary>
    [DataField]
    public SoundSpecifier CultistAbductionSound = new SoundPathSpecifier("/Audio/_Sunrise/Effects/Schizophrenia/abducting.ogg");

    /// <summary>
    /// Количество вариантов жутких попапов при появлении культистов в локализации.
    /// </summary>
    [DataField]
    public int CultistPopupPhraseCount = 5;

    /// <summary>
    /// Эмоут, который автоматически срабатывает при пробуждении после галлюцинации с культистами.
    /// </summary>
    [DataField]
    public ProtoId<EmotePrototype> CultistWakeEmote = "Scream";

    /// <summary>
    /// Время завершения текущей галлюцинации с культистами во сне.
    /// </summary>
    [DataField, AutoPausedField, AutoNetworkedField]
    public TimeSpan CultistAbductionEndTime;

    #endregion

    #region Окровавленные трупы и исчезновение живых
    /// <summary>
    /// Длительность плавного ухода тёмной виньетки за пределы экрана в конце галлюцинации с трупами (в секундах).
    /// </summary>
    [DataField]
    public float CorpsesFadeOutDuration = 1.5f;

    /// <summary>
    /// Жуткий звук, проигрываемый при появлении окровавленных трупов и исчезновении живых людей.
    /// </summary>
    [DataField]
    public SoundSpecifier? BloodyCorpsesSound = new SoundPathSpecifier("/Audio/_Sunrise/Effects/Schizophrenia/spoopyscary.ogg");

    /// <summary>
    /// Минимальная длительность галлюцинации с трупами вокруг и исчезновением живых людей (в секундах).
    /// </summary>
    [DataField]
    public float MinCorpsesDuration = 8f;

    /// <summary>
    /// Максимальная длительность галлюцинации с трупами вокруг и исчезновением живых людей (в секундах).
    /// </summary>
    [DataField]
    public float MaxCorpsesDuration = 12f;

    /// <summary>
    /// Минимальное количество фантомных трупов вокруг игрока.
    /// </summary>
    [DataField]
    public int MinCorpseCount = 3;

    /// <summary>
    /// Максимальное количество фантомных трупов вокруг игрока.
    /// </summary>
    [DataField]
    public int MaxCorpseCount = 5;

    /// <summary>
    /// Минимальное количество разбросанных органов и ошмётков вокруг игрока.
    /// </summary>
    [DataField]
    public int MinOrganCount = 4;

    /// <summary>
    /// Максимальное количество разбросанных органов и ошмётков вокруг игрока.
    /// </summary>
    [DataField]
    public int MaxOrganCount = 7;

    /// <summary>
    /// Радиус спавна трупов и органов вокруг игрока (в тайлах).
    /// </summary>
    [DataField]
    public float CorpseSpawnRadius = 5.5f;

    /// <summary>
    /// Радиус, в котором живые люди временно становятся невидимыми для игрока во время галлюцинации с трупами (в тайлах).
    /// </summary>
    [DataField]
    public float HideLivingRadius = 15f;

    /// <summary>
    /// Прототипы органов и ошмётков, появляющихся вокруг трупов.
    /// </summary>
    [DataField]
    public List<EntProtoId> HallucinationOrganPrototypes = new()
    {
        "OrganHumanHeart",
        "OrganHumanLungs",
        "OrganHumanLiver",
        "OrganHumanKidneys",
        "OrganHumanBrain",
        "FoodMeatHuman"
    };

    #endregion

    #region Вкусы

    /// <summary>
    /// Заранее выбранный сервером галлюцинаторный вкус для следующего приёма пищи (для синхронного предсказания).
    /// </summary>
    [DataField, AutoNetworkedField]
    public ProtoId<FlavorPrototype>? NextHallucinationFlavor;

    /// <summary>
    /// Вероятность подмены вкуса еды и напитков на галлюцинаторный (при стадии тяжести от <see cref="MinFlavorHallucinationStage"/> и выше).
    /// </summary>
    [DataField, AutoNetworkedField]
    public float FlavorHallucinationChance = 0.01f;

    /// <summary>
    /// Минимальная стадия тяжести симптомов, начиная с которой возможна подмена вкуса еды.
    /// </summary>
    [DataField, AutoNetworkedField]
    public short MinFlavorHallucinationStage = 1;

    /// <summary>
    /// Флаг необходимости перебросить <see cref="NextHallucinationFlavor"/> на сервере после совершённого укуса или глотка.
    /// </summary>
    public bool NeedsFlavorReroll;

    /// <summary>
    /// Список прототипов вкусов, которыми подменяется нормальный вкус еды при галлюцинации.
    /// </summary>
    [DataField, AutoNetworkedField]
    public List<ProtoId<FlavorPrototype>> HallucinationFlavors = new()
    {
        "SchizoMaggots",
        "SchizoRottenMeat",
        "SchizoAshAndBlood",
        "SchizoRustAndBile",
        "SchizoSpoiledPus",
        "SchizoWarmBlood",
        "SchizoStagnantCorpseWater",
        "SchizoLiquidPus",
        "SchizoBileAndAcid",
        "SchizoRottenSlime",
    };
    #endregion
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
    TeslaApproach,
    PhantomAirlockSteps,
    SpeechReplace,
    BrainTickle,
    BloodyCorpses,
    CultistAbduction,
    SameFace,
    ShadowStalker,
    ShadowStalkerCaught
}


/// <summary>
/// Сетевое событие, отправляемое с сервера конкретному клиенту для запуска галлюцинации.
/// </summary>
[Serializable, NetSerializable]
public sealed partial class SchizophreniaHallucinationEvent(
    HallucinationType type,
    NetEntity target,
    float duration = 0f,
    string? customText = null,
    int variant = 0,
    NetEntity? templateEntity = null,
    EntProtoId? templatePrototype = null) : EntityEventArgs
{
    public HallucinationType Type = type;
    public NetEntity Target = target;
    public float Duration = duration;
    public string? CustomText = customText;
    public int Variant = variant;
    public NetEntity? TemplateEntity = templateEntity;
    public EntProtoId? TemplatePrototype = templatePrototype;
}

/// <summary>
/// Действия администратора в окне управления шизофренией.
/// </summary>
[Serializable, NetSerializable]
public enum SchizophreniaAdminAction : byte
{
    Toggle,
    StageDown,
    StageUp,
    Trigger
}

/// <summary>
/// Единое сетевое событие от клиента администратора для управления шизофренией цели.
/// </summary>
[Serializable, NetSerializable]
public sealed partial class SchizophreniaAdminActionEvent(
    NetEntity target,
    SchizophreniaAdminAction action,
    HallucinationType type = default,
    string? customText = null) : EntityEventArgs
{
    public NetEntity Target = target;
    public SchizophreniaAdminAction Action = action;
    public HallucinationType Type = type;
    public string? CustomText = customText;
}
