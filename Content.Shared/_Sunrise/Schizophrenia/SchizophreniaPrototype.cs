using Content.Shared.Alert;
using Content.Shared.Chat.Prototypes;
using Content.Shared.Nutrition;
using Robust.Shared.Audio;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Shared._Sunrise.Schizophrenia;

[Prototype("schizophreniaConfig")]
public sealed partial class SchizophreniaPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    #region Стадии и лечение
    [DataField] public EntProtoId SuppressionStatusEffect = "SunriseStatusEffectSchizophreniaSuppression";
    [DataField] public float MaxSuppressionDuration = 2400f;
    [DataField] public float Stage4SuppressionGainMultiplier = 0.167f;
    [DataField] public ProtoId<AlertPrototype> SeverityAlert = "SchizophreniaSeverity";
    [DataField] public short MaxSeverityStage = 4;
    [DataField] public List<float> StageProgressionIntervals = new() { 480f, 900f, 1500f, 2100f };
    [DataField] public float LateStageProgressionDelay = 1200f;
    [DataField] public float Stage4IntervalMultiplier = 0.65f;
    [DataField] public int EctShocksRequired = 3;
    [DataField] public float MinSocialSymptomInterval = 180f;
    [DataField] public float MaxSocialSymptomInterval = 300f;
    [DataField] public int SocialSymptomPhraseCount = 6;
    [DataField] public float TreatmentStepInterval = 5f;
    #endregion

    #region Таймеры и шансы эпизодов
    [DataField] public float InitialGracePeriod = 180f;
    [DataField] public float LightEpisodeInterval = 300f;
    [DataField] public float LightEpisodeChance = 0.85f;
    [DataField] public float MediumEpisodeInterval = 900f;
    [DataField] public float MediumEpisodeChance = 0.8f;
    [DataField] public float HeavyEpisodeInterval = 1800f;
    [DataField] public float HeavyEpisodeChance = 0.5f;
    [DataField] public float SpaceHallucinationWeightChance = 0.25f;
    [DataField] public float OverlapRetryDelay = 15f;
    #endregion

    #region Голоса и речь
    [DataField] public float VoiceKillTargetChance = 0.45f;
    [DataField] public int VoiceKillPhraseCount = 3;
    [DataField] public SoundSpecifier? WhisperSound;
    [DataField] public int SpeechPhraseCount = 15;
    [DataField] public float FakeSpeechRadius = 7f;
    [DataField] public int SpeechReplaceListCount = 3;
    [DataField] public int SpeechReplacePhrasesPerList = 7;
    [DataField] public float SpeechReplaceDuration = 15f;
    [DataField] public float SpeechReplaceCooldown = 600f;
    [DataField] public float SpeechReplaceChance = 0.25f;
    #endregion

    #region Шлюз, шаги, космос и глаза в UI
    [DataField] public float EmptyAreaRadius = 12f;
    [DataField] public SoundSpecifier PhantomAirlockSound = new SoundPathSpecifier("/Audio/Machines/airlock_open.ogg");
    [DataField] public SoundSpecifier PhantomFootstepSound = new SoundCollectionSpecifier("FootstepPlating");
    [DataField] public int PhantomStepCount = 5;
    [DataField] public float PhantomStepInterval = 0.32f;
    [DataField] public float MinSpaceDuration = 7f;
    [DataField] public float MaxSpaceDuration = 12f;
    [DataField] public SpriteSpecifier EyeUiSprite = new SpriteSpecifier.Texture(new ResPath("Interface/Actions/eyeopen.png"));
    [DataField] public SoundSpecifier EyeUiDroneSound = new SoundPathSpecifier("/Audio/_Sunrise/Effects/Schizophrenia/hum.ogg");
    [DataField] public int EyeUiPhraseCount = 6;
    [DataField] public float MinEyeUiDuration = 8f;
    [DataField] public float MaxEyeUiDuration = 15f;
    [DataField] public float EyeUiFadeOutDuration = 1.5f;
    #endregion

    #region Экранные фильтры (BrainTickle)
    [DataField] public SoundSpecifier BrainTickle1Sound = new SoundPathSpecifier("/Audio/_Sunrise/Effects/Schizophrenia/braintickle1.ogg");
    [DataField] public float BrainTickle1Duration = 8f;
    [DataField] public float BrainTickle4EmoteInterval = 2f;
    [DataField] public List<ProtoId<EmotePrototype>> BrainTickle4Emotes = new() { "Scream", "verbs-dataset-124" };
    [DataField] public SoundSpecifier BrainTickle2Sound = new SoundPathSpecifier("/Audio/_Sunrise/Effects/Schizophrenia/braintickle2.ogg");
    [DataField] public float BrainTickle2Duration = 8f;
    [DataField] public SoundSpecifier BrainTickle3Sound = new SoundPathSpecifier("/Audio/_Sunrise/Effects/Schizophrenia/braintickle3.ogg");
    [DataField] public float BrainTickle3Duration = 10f;
    [DataField] public SoundSpecifier BrainTickle4Sound = new SoundPathSpecifier("/Audio/_Sunrise/Effects/Schizophrenia/braintickle4.ogg");
    [DataField] public float BrainTickle4Duration = 12f;
    [DataField] public float BrainTickle4StunDuration = 12f;
    #endregion

    #region Чёрный силуэт (ShadowStalker)
    [DataField] public float ShadowStalkerInitialDuration = 15f;
    [DataField] public float ShadowStalkerSilenceDelay = 3f;
    [DataField] public float ShadowStalkerChaseDuration = 15f;
    [DataField] public float ShadowStalkerFadeOutDuration = 1.5f;
    [DataField] public float ShadowStalkerSpeedOffset = 0.02f;
    [DataField] public float MinShadowStalkerSpawnRadius = 6f;
    [DataField] public float MaxShadowStalkerSpawnRadius = 8f;
    [DataField] public float ShadowStalkerHideRadius = 20f;
    [DataField] public float ShadowStalkerCatchDistance = 0.5f;
    [DataField] public float ShadowStalkerStaminaDamage = 150f;
    [DataField] public float ShadowStalkerCrashDuration = 1f;
    [DataField] public ProtoId<EmotePrototype> ShadowStalkerScreamEmote = "Scream";
    [DataField] public SoundSpecifier? ShadowStalkerInitialSound = new SoundPathSpecifier("/Audio/_Sunrise/Effects/Schizophrenia/initial.ogg");
    [DataField] public SoundSpecifier? ShadowStalkerChaseSound = new SoundPathSpecifier("/Audio/_Sunrise/Effects/Schizophrenia/chase.ogg");
    [DataField] public SoundSpecifier? ShadowStalkerCrashSound = new SoundPathSpecifier("/Audio/_Sunrise/Effects/Schizophrenia/caught.ogg");
    #endregion

    #region Капгра, Тесла и фантомы
    [DataField] public SoundSpecifier? SameFaceSound = new SoundPathSpecifier("/Audio/_Sunrise/Effects/Schizophrenia/suddenoneman.ogg");
    [DataField] public float MinSameFaceDuration = 15f;
    [DataField] public float MaxSameFaceDuration = 25f;
    [DataField] public float SameFaceRadius = 20f;
    [DataField] public float SameFaceMonsterChance = 0.5f;

    [DataField] public SpriteSpecifier PhantomTeslaSprite = new SpriteSpecifier.Rsi(new ResPath("Structures/Power/Generation/Tesla/energy_ball.rsi"), "energy_ball");
    [DataField] public SoundSpecifier PhantomTeslaImpactSound = new SoundPathSpecifier("/Audio/Effects/Lightning/lightningshock.ogg");
    [DataField] public float MinTeslaSpawnRadius = 12f;
    [DataField] public float MaxTeslaSpawnRadius = 16f;
    [DataField] public float PhantomTeslaSpeed = 9f;
    [DataField] public float PhantomTeslaMaxDuration = 4f;

    [DataField] public float MinAttackerSpawnRadius = 2.5f;
    [DataField] public float MaxAttackerSpawnRadius = 4.5f;
    [DataField] public float MinAttackerDuration = 5f;
    [DataField] public float MaxAttackerDuration = 8f;
    [DataField] public float PlayerCloneAttackChance = 0.35f;
    [DataField] public float RusherSpeedMultiplier = 2.8f;
    [DataField] public float RusherMaxDuration = 5f;
    [DataField] public List<EntProtoId> EnemyPrototypes = new() { "MobHumanLoneNuclearOperative", "MobRatKing", "MobFleshJared", "MobFleshGolem", "MobCarp", "MobClownSpider" };
    [DataField] public List<EntProtoId> EnemyWeapons = new() { "EnergySword", "CrowbarRed", "CombatKnife" };
    [DataField] public List<EntProtoId> CritterPrototypes = new() { "MobGiantSpiderAngry", "MobMouse", "MobRatServant" };
    #endregion

    #region Самоубийство, культисты, трупы и вкусы
    [DataField] public EntProtoId FakeSuicideGunPrototype = "WeaponPistolMk58";
    [DataField] public float FakeSuicideVignetteInDuration = 0.25f;
    [DataField] public float FakeSuicideVignetteDuration = 6f;
    [DataField] public SoundSpecifier FakeGunshotSound = new SoundPathSpecifier("/Audio/_Sunrise/Effects/Schizophrenia/gunshot.ogg");
    [DataField] public SoundSpecifier FakeSuicideShockedSound = new SoundPathSpecifier("/Audio/_Sunrise/Effects/Schizophrenia/shocked.ogg");
    [DataField] public float MinSuicideSpawnRadius = 8.5f;
    [DataField] public float MaxSuicideSpawnRadius = 11f;
    [DataField] public float FakeSuicideDetectRadius = 7.5f;
    [DataField] public float FakeSuicideStopDistance = 4f;
    [DataField] public float FakeSuicideShotDelay = 2f;
    [DataField] public float FakeSuicideWaitTimeout = 25f;
    [DataField] public float FakeSuicidePostShotDuration = 3.5f;
    [DataField] public float FakeSuicideSpeakChance = 0.3f;
    [DataField] public float FakeSuicideSpeakRadius = 5f;
    [DataField] public int FakeSuicidePhraseCount = 5;

    [DataField] public float CultistAbductionCooldown = 300f;
    [DataField] public short CultistAbductionMinStage = 3;
    [DataField] public float CultistAbductionChance = 0.2f;
    [DataField] public float CultistAbductionDuration = 7f;
    [DataField] public int CultistCount = 4;
    [DataField] public float MinCultistSpawnRadius = 1.5f;
    [DataField] public float MaxCultistSpawnRadius = 2.5f;
    [DataField] public float CultistApproachSpeed = 0.30f;
    [DataField] public EntProtoId CultistRobePrototype = "ClothingOuterRobesCult";
    [DataField] public EntProtoId CultistHoodPrototype = "ClothingHeadHatHoodCulthood";
    [DataField] public EntProtoId CultistShoesPrototype = "ClothingShoesCult";
    [DataField] public SoundSpecifier CultistAbductionSound = new SoundPathSpecifier("/Audio/_Sunrise/Effects/Schizophrenia/abducting.ogg");
    [DataField] public int CultistPopupPhraseCount = 5;
    [DataField] public ProtoId<EmotePrototype> CultistWakeEmote = "Scream";

    [DataField] public float CorpsesFadeOutDuration = 1.5f;
    [DataField] public SoundSpecifier? BloodyCorpsesSound = new SoundPathSpecifier("/Audio/_Sunrise/Effects/Schizophrenia/spoopyscary.ogg");
    [DataField] public float MinCorpsesDuration = 8f;
    [DataField] public float MaxCorpsesDuration = 12f;
    [DataField] public int MinCorpseCount = 3;
    [DataField] public int MaxCorpseCount = 5;
    [DataField] public int MinOrganCount = 4;
    [DataField] public int MaxOrganCount = 7;
    [DataField] public float CorpseSpawnRadius = 5.5f;
    [DataField] public float HideLivingRadius = 15f;
    [DataField] public List<EntProtoId> HallucinationOrganPrototypes = new() { "OrganHumanHeart", "OrganHumanLungs", "OrganHumanLiver", "OrganHumanKidneys", "OrganHumanBrain", "FoodMeatHuman" };

    [DataField] public float FlavorHallucinationChance = 0.01f;
    [DataField] public short MinFlavorHallucinationStage = 1;
    [DataField] public List<ProtoId<FlavorPrototype>> HallucinationFlavors = new()
    {
        "SchizoMaggots", "SchizoRottenMeat", "SchizoAshAndBlood", "SchizoRustAndBile",
        "SchizoSpoiledPus", "SchizoWarmBlood", "SchizoStagnantCorpseWater",
        "SchizoLiquidPus", "SchizoBileAndAcid", "SchizoRottenSlime",
    };
    #endregion
}

