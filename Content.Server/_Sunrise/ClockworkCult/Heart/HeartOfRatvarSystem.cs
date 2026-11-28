using Content.Shared._Sunrise.ClockworkCult.ItemEnchant;
using Content.Server._Sunrise.AnnouncementSpeaker;
using Content.Server._Sunrise.ClockworkCult.GameRule;
using Content.Server._Sunrise.ClockworkCult.Silicons;
using Content.Server._Sunrise.TTS;
using Content.Server._Sunrise.WorldConversion;
using Content.Server.Chat.Managers;
using Content.Server.Chat.Systems;
using Content.Server.Destructible;
using Content.Server.EUI;
using Content.Server.Explosion.EntitySystems;
using Content.Server.GameTicking;
using Content.Server.Pinpointer;
using Content.Server.RoundEnd;
using Content.Shared._Sunrise.ClockworkCult;
using Content.Shared._Sunrise.ClockworkCult.Components;
using Content.Shared._Sunrise.ClockworkCult.Effects;
using Content.Shared._Sunrise.Disguise;
using Content.Shared._Sunrise.Effects;
using Content.Shared._Sunrise.ItemEnchant;
using Content.Shared.ActionBlocker;
using Content.Shared.AlertLevel;
using Content.Shared.Bible.Components;
using Content.Shared.Body;
using Content.Shared.Body.Components;
using Content.Shared.Body.Systems;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.Damage;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.DoAfter;
using Content.Shared.Emp;
using Content.Shared.Examine;
using Content.Shared.GameTicking;
using Content.Shared.Ghost.Components;
using Content.Shared.Gibbing;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Humanoid;
using Content.Shared.Mind;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Pinpointer;
using Content.Shared.Popups;
using Content.Shared.Roles;
using Content.Shared.Silicons.Borgs.Components;
using Content.Shared.Silicons.StationAi;
using Content.Shared.StatusEffectNew;
using Content.Shared.Stunnable;
using Content.Shared.Throwing;
using Content.Shared.Wall;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Server._Sunrise.ClockworkCult.Heart;

/// <summary>
/// Серверная система Сердца Ратвара и Ковчега Правосудия: призыв на Алтаре, доставка трёх небесных деталей,
/// заводной указатель, пульсы и чары Сердца, активный цикл Ковчега, срыв, прорыв и пробуждение Ратвара.
/// </summary>
public sealed partial class HeartOfRatvarSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private DamageableSystem _damageable = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private ExplosionSystem _explosion = default!;
    [Dependency] private ChatSystem _chat = default!;
    [Dependency] private ClockworkCultRuleSystem _ruleSystem = default!;
    [Dependency] private WorldConversionSystem _worldConversion = default!;
    [Dependency] private RoundEndSystem _roundEnd = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedStunSystem _stun = default!;
    [Dependency] private StatusEffectsSystem _statusEffects = default!;
    [Dependency] private SharedEmpSystem _emp = default!;
    [Dependency] private BloodstreamSystem _bloodstream = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private NavMapSystem _navMap = default!;
    [Dependency] private SharedPinpointerSystem _pinpointer = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private ClockworkItemEnchantSystem _itemEnchant = default!;
    [Dependency] private DisguiseSystem _disguise = default!;
    [Dependency] private SharedPointLightSystem _pointLight = default!;
    [Dependency] private SharedMapSystem _maps = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private AnnouncementSpeakerSystem _announcementSpeaker = default!;
    [Dependency] private TTSSystem _tts = default!;
    [Dependency] private EuiManager _euiManager = default!;
    [Dependency] private SharedPhysicsSystem _physics = default!;
    [Dependency] private ActionBlockerSystem _actionBlocker = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private ThrowingSystem _throwing = default!;
    [Dependency] private GameTicker _gameTicker = default!;
    [Dependency] private AlertLevelSystem _alertLevel = default!;
    [Dependency] private ITileDefinitionManager _tileDefMan = default!;
    [Dependency] private ClockworkCultistSystem _cultistSystem = default!;
    [Dependency] private SharedSunriseExpandingWaveSystem _expandingWave = default!;
    [Dependency] private ClockworkWaveSystem _clockworkWave = default!;
    [Dependency] private SharedMindSystem _mind = default!;
    [Dependency] private SharedRoleSystem _roles = default!;
    [Dependency] private GibbingSystem _gibbing = default!;
    [Dependency] private ExamineSystemShared _examine = default!;
    [Dependency] private ClockworkBorgUpgradeSystem _borgUpgrade = default!;
    [Dependency] private IChatManager _chatMan = default!;
    [Dependency] private SharedContainerSystem _container = default!;

    [Dependency] private EntityQuery<TransformComponent> _xformQuery = default!;
    [Dependency] private EntityQuery<ClockworkCultistComponent> _cultistQuery = default!;
    [Dependency] private EntityQuery<MobStateComponent> _mobStateQuery = default!;
    [Dependency] private EntityQuery<BloodstreamComponent> _bloodstreamQuery = default!;
    [Dependency] private EntityQuery<BibleUserComponent> _bibleUserQuery = default!;
    [Dependency] private EntityQuery<ActiveItemEnchantComponent> _activeEnchantQuery = default!;
    [Dependency] private EntityQuery<EnchantableItemComponent> _enchantableQuery = default!;
    [Dependency] private EntityQuery<PinpointerComponent> _pinpointerQuery = default!;
    [Dependency] private EntityQuery<ClockworkPartComponent> _partQuery = default!;
    [Dependency] private EntityQuery<ClockworkShardComponent> _shardQuery = default!;
    [Dependency] private EntityQuery<BorgChassisComponent> _borgQuery = default!;
    [Dependency] private EntityQuery<HeartOfRatvarComponent> _heartQuery = default!;
    [Dependency] private EntityQuery<ArkOfClockworkJusticarComponent> _arkQuery = default!;
    [Dependency] private EntityQuery<MapGridComponent> _gridQuery = default!;
    [Dependency] private EntityQuery<PhysicsComponent> _physicsQuery = default!;
    [Dependency] private EntityQuery<WallComponent> _wallQuery = default!;
    [Dependency] private EntityQuery<DestructibleComponent> _destructibleQuery = default!;
    [Dependency] private EntityQuery<DamageableComponent> _damageableQuery = default!;
    [Dependency] private EntityQuery<GodmodeComponent> _godmodeQuery = default!;
    [Dependency] private EntityQuery<GhostComponent> _ghostQuery = default!;
    [Dependency] private EntityQuery<HumanoidProfileComponent> _humanoidQuery = default!;
    [Dependency] private EntityQuery<ClockworkMarauderComponent> _marauderQuery = default!;
    [Dependency] private EntityQuery<CogscarabComponent> _scarabQuery = default!;
    [Dependency] private EntityQuery<ClockworkAnimalComponent> _clockworkAnimalQuery = default!;
    [Dependency] private EntityQuery<ClockworkBorgComponent> _clockBorgQuery = default!;
    [Dependency] private EntityQuery<ClockworkConvertedAiCoreComponent> _convertedAiCoreQuery = default!;
    [Dependency] private EntityQuery<StationAiCoreComponent> _aiCoreQuery = default!;
    [Dependency] private EntityQuery<RatvarJusticiarComponent> _ratvarQuery = default!;
    [Dependency] private EntityQuery<ActorComponent> _actorQuery = default!;
    [Dependency] private EntityQuery<BodyComponent> _bodyQuery = default!;
    [Dependency] private EntityQuery<ContainerManagerComponent> _containerManagerQuery = default!;

    private static readonly ProtoId<ReagentPrototype> EpinephrineReagent = "Epinephrine";

    private static readonly SoundSpecifier DisruptedSound = new SoundPathSpecifier("/Audio/_Sunrise/ClockworkCult/clockcult_gateway_disrupted.ogg", AudioParams.Default.WithVolume(-2f));
    private static readonly SoundSpecifier RatvarRisesSound = new SoundPathSpecifier("/Audio/_Sunrise/ClockworkCult/ratvar_rises.ogg");
    private static readonly SoundSpecifier RatvarRevealSound = new SoundPathSpecifier("/Audio/_Sunrise/ClockworkCult/ratvar_reveal.ogg");
    private static readonly SoundSpecifier RatvarAwakeningThemeSound = new SoundPathSpecifier("/Audio/_Sunrise/ClockworkCult/clockcult.ogg", AudioParams.Default.WithVolume(-5f));
    private static readonly SoundSpecifier RatvarApocalypseLoopSound = new SoundPathSpecifier("/Audio/Ambience/ambireebe3.ogg", AudioParams.Default.WithLoop(true).WithVolume(-4f));
    private static readonly SoundSpecifier RatvarApocalypseReturnLoopSound = new SoundPathSpecifier("/Audio/Ambience/ambireebe3.ogg", AudioParams.Default.WithLoop(true).WithVolume(-26f));
    private static readonly SoundSpecifier ApocalypseChargeSound = new SoundPathSpecifier("/Audio/_Sunrise/ClockworkCult/ratvar_rises.ogg", AudioParams.Default);
    private static readonly SoundSpecifier ApocalypseWaveBlastSound = new SoundPathSpecifier("/Audio/_Sunrise/ClockworkCult/ratvar_attack.ogg", AudioParams.Default.WithVolume(1f));
    private static readonly SoundSpecifier ApocalypsePowerOffSound = new SoundPathSpecifier("/Audio/Effects/gateway_off.ogg");
    private static readonly SoundSpecifier HeartBeatSound = new SoundPathSpecifier("/Audio/_Sunrise/ClockworkCult/heart_beat.ogg");
    private static readonly SoundSpecifier ArkInvokeSound = new SoundPathSpecifier("/Audio/_Sunrise/ClockworkCult/invoke_general.ogg", AudioParams.Default.WithVolume(-6f));
    private static readonly SoundSpecifier ArkStage1LoopSound = new SoundPathSpecifier("/Audio/_Sunrise/ClockworkCult/clockcult_gateway_charging.ogg", AudioParams.Default.WithLoop(true).WithVolume(-10f));
    private static readonly SoundSpecifier ArkStage2LoopSound = new SoundPathSpecifier("/Audio/_Sunrise/ClockworkCult/clockcult_gateway_active.ogg", AudioParams.Default.WithLoop(true).WithVolume(-6f));
    private static readonly SoundSpecifier ArkStage3LoopSound = new SoundPathSpecifier("/Audio/_Sunrise/ClockworkCult/clockcult_gateway_closing.ogg", AudioParams.Default.WithLoop(true).WithVolume(-3f));

    private static readonly DamageSpecifier BasicPulseHealDamage = new()
    {
        DamageDict =
        {
            ["Blunt"] = -10,
            ["Slash"] = -10,
            ["Piercing"] = -10,
            ["Heat"] = -15,
            ["Shock"] = -15,
        }
    };

    private static readonly DamageSpecifier EnchantPulseHealDamage = new()
    {
        DamageDict =
        {
            ["Blunt"] = -30,
            ["Slash"] = -25,
            ["Piercing"] = -25,
            ["Heat"] = -40,
            ["Shock"] = -20,
            ["Cold"] = -20,
        }
    };

    private static readonly DamageSpecifier RatvarAnimalFullHealDamage = new()
    {
        DamageDict =
        {
            ["Blunt"] = -200,
            ["Slash"] = -200,
            ["Piercing"] = -200,
            ["Heat"] = -200,
            ["Shock"] = -200,
            ["Cold"] = -200,
        }
    };

    private static readonly ClockworkPartType[] PinpointerModes =
    {
        ClockworkPartType.Dial,
        ClockworkPartType.Upper,
        ClockworkPartType.Lower,
    };

    private static readonly TimeSpan PartBoundsCheckInterval = TimeSpan.FromSeconds(2.5);

    private readonly HashSet<EntityUid> _lookupBuffer = new();
    private readonly List<EntityUid> _consumeBuffer = new();
    private readonly HashSet<EntityUid> _stationGridsBuffer = new();
    private readonly List<EntityCoordinates> _warpPointsBuffer = new();
    private readonly List<EntityUid> _wallDismantleBuffer = new();
    private readonly Queue<EntityUid> _empContainerQueue = new();
    private readonly List<EntityUid> _empItemBuffer = new();
    private readonly Dictionary<EntityUid, ConfirmSummonHeartEui> _activeAltarConfirmDialogs = new();
    private readonly List<EntityUid> _staleAltarDialogsBuffer = new();
    private readonly HashSet<EntityUid> _stoppedRituals = new();
    private TimeSpan _nextPartBoundsCheck = TimeSpan.Zero;
    private TimeSpan _nextAltarConfirmCheck;

    public override void Initialize()
    {
        base.Initialize();

        InitializeAltar();
        InitializeSeals();
        InitializeEnchants();
        InitializeArk();

        SubscribeLocalEvent<HeartOfRatvarComponent, ComponentShutdown>(OnHeartShutdown);
        SubscribeLocalEvent<ClockworkCultRuleComponent, ComponentShutdown>(OnRuleShutdown);
        SubscribeLocalEvent<ClockworkCultRuleEndedEvent>(OnRuleEnded);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(OnRoundRestartCleanup);
        SubscribeLocalEvent<GetClockworkAltarLocationEvent>(OnGetAltarLocation);
    }

    private void OnRuleShutdown(Entity<ClockworkCultRuleComponent> ent, ref ComponentShutdown args)
    {
        CancelRitualSequence(ent.Comp);
    }

    private void OnRuleEnded(ClockworkCultRuleEndedEvent args)
    {
        CancelRitualSequence(args.Rule);
    }

    private void CancelRitualSequence(ClockworkCultRuleComponent rule)
    {
        StopApocalypseAmbient(rule);
        if (rule.ActiveHeart is { } stoppedHeart)
            _stoppedRituals.Add(stoppedHeart);
        if (rule.ActiveArk is { } stoppedArk)
            _stoppedRituals.Add(stoppedArk);
        if (rule.ActiveRatvar is { } stoppedRatvar)
            _stoppedRituals.Add(stoppedRatvar);
        rule.ApocalypseActive = false;
        rule.ApocalypseOutcome = ClockworkApocalypseOutcome.Cancelled;
        if (rule.ApocalypseConversionStarted)
        {
            _worldConversion.ClearPendingConversions();
            rule.ApocalypseConversionStarted = false;
        }

        if (rule.ActiveHeart is { } heart && _heartQuery.TryComp(heart, out var heartComp))
            StopHeartSounds(heartComp);
        if (rule.ActiveArk is { } ark && _arkQuery.TryComp(ark, out var arkComp))
            StopArkSounds(arkComp);
        RaiseNetworkEvent(new ClockworkApocalypseOverlayEvent(ClockworkWorldShaderPhase.None));
    }

    private bool IsRitualUnavailable(EntityUid uid)
    {
        return TerminatingOrDeleted(uid) || EntityManager.IsQueuedForDeletion(uid) || _stoppedRituals.Contains(uid);
    }

    /// <summary>
    /// Откатывает только потерю отслеживаемого объекта. Сначала снимает ссылку, поэтому повторный вызов безопасен.
    /// </summary>
    private bool RollbackLostRitual(EntityUid uid)
    {
        var rule = _ruleSystem.GetRule();
        if (rule == null || rule.Stage == ClockworkCultStage.HasRisen ||
            (rule.ActiveHeart != uid && rule.ActiveArk != uid))
            return false;

        var wasHeart = rule.ActiveHeart == uid;
        rule.ActiveHeart = null;
        rule.ActiveArk = null;
        rule.RemainingSeals = 3;
        rule.Stage = ClockworkCultStage.NeedHeart;
        var parts = EntityQueryEnumerator<ClockworkPartComponent>();
        while (parts.MoveNext(out var part, out _))
            QueueDel(part);

        _ruleSystem.NotifyCultists(Loc.GetString(wasHeart
            ? "clockwork-heart-destroyed-rollback"
            : "clockwork-ark-fallen-rollback"));
        RaiseNetworkEvent(new ClockworkApocalypseOverlayEvent(ClockworkWorldShaderPhase.None));
        UpdateAllPinpointers();
        return true;
    }

    private void OnRoundRestartCleanup(RoundRestartCleanupEvent ev)
    {
        var query = EntityQueryEnumerator<ClockworkCultRuleComponent>();
        while (query.MoveNext(out _, out var rule))
        {
            CancelRitualSequence(rule);
        }

        _stoppedRituals.Clear();
        _nextPartBoundsCheck = TimeSpan.Zero;
        _nextAltarConfirmCheck = TimeSpan.Zero;
        _activeAltarConfirmDialogs.Clear();
        _staleAltarDialogsBuffer.Clear();
        _lookupBuffer.Clear();
        _consumeBuffer.Clear();
        _stationGridsBuffer.Clear();
        _warpPointsBuffer.Clear();
        _wallDismantleBuffer.Clear();
        _empContainerQueue.Clear();
        _empItemBuffer.Clear();
    }

    private void StopApocalypseAmbient(ClockworkCultRuleComponent rule)
    {
        if (rule.ApocalypseAmbientStream != null)
            rule.ApocalypseAmbientStream = _audio.Stop(rule.ApocalypseAmbientStream);

        if (rule.ApocalypseChargeStream != null)
            rule.ApocalypseChargeStream = _audio.Stop(rule.ApocalypseChargeStream);

        rule.ApocalypseChargeStarted = false;
        rule.ApocalypseSilenceApplied = false;
        rule.ApocalypseAmbientReturned = false;
        rule.NextApocalypseAudioUpdate = TimeSpan.Zero;
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var curTime = _timing.CurTime;

        if (_activeAltarConfirmDialogs.Count > 0 && curTime >= _nextAltarConfirmCheck)
        {
            _nextAltarConfirmCheck = curTime + TimeSpan.FromSeconds(1);
            ValidateOpenAltarConfirmDialogs();
        }

        if (curTime >= _nextPartBoundsCheck)
        {
            _nextPartBoundsCheck = curTime + PartBoundsCheckInterval;
            CheckPartsStationBounds();
        }

        UpdateHearts(curTime);
        UpdateArks(curTime);
        UpdateRatvarJusticiars(curTime, frameTime);
        UpdateRatvarApocalypse(curTime);
    }

    private void OnGetAltarLocation(ref GetClockworkAltarLocationEvent args)
    {
        var location = FormattedMessage.RemoveMarkupOrThrow(_navMap.GetNearestBeaconString(args.Altar, onlyName: true));
        if (!string.IsNullOrWhiteSpace(location))
            args.Location = location;
    }

    private string GetLocationOrUnknown(EntityCoordinates coords)
    {
        var location = FormattedMessage.RemoveMarkupOrThrow(_navMap.GetNearestBeaconString(_transform.ToMapCoordinates(coords), true));
        return string.IsNullOrWhiteSpace(location)
            ? Loc.GetString("clockwork-location-unknown")
            : location;
    }

    private bool IsAudioStreamActive(EntityUid? stream)
    {
        return stream != null &&
               !TerminatingOrDeleted(stream.Value) &&
               !EntityManager.IsQueuedForDeletion(stream.Value);
    }

    private void StopHeartSounds(HeartOfRatvarComponent heart)
    {
        if (heart.TickAudioStream != null)
            heart.TickAudioStream = _audio.Stop(heart.TickAudioStream);

        if (heart.PulseAudioStream != null)
            heart.PulseAudioStream = _audio.Stop(heart.PulseAudioStream);
    }

    private void OnHeartShutdown(Entity<HeartOfRatvarComponent> ent, ref ComponentShutdown args)
    {
        StopHeartSounds(ent.Comp);
        RollbackLostRitual(ent.Owner);
    }
}
