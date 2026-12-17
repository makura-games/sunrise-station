using Content.Server._Sunrise.Maps;
using Content.Server.Ghost.Roles.Components;
using Content.Shared._Sunrise.ClockworkCult.ItemEnchant;
using Content.Server._Sunrise.AreaEffects;
using Content.Server._Sunrise.ClockworkCult.Ratvar;
using Content.Shared.EntityEffects;
using Content.Server._Sunrise.ClockworkCult.GameRule;
using Content.Server._Sunrise.WorldConversion;
using Content.Server.Chat.Systems;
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
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.DoAfter;
using Content.Shared.GameTicking;
using Content.Shared.Ghost.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Content.Shared.Stunnable;
using Content.Shared.Throwing;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Systems;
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
    [Dependency] private AreaEffectSystem _areaEffects = default!;
    [Dependency] private ClockworkPowerPulseSystem _powerPulse = default!;
    [Dependency] private RatvarJusticiarSystem _ratvarJusticiar = default!;
    [Dependency] private SharedEntityEffectsSystem _effects = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private DamageableSystem _damageable = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private ExplosionSystem _explosion = default!;
    [Dependency] private ChatSystem _chat = default!;
    [Dependency] private ClockworkCultRuleSystem _ruleSystem = default!;
    [Dependency] private WorldConversionSystem _worldConversion = default!;
    [Dependency] private WorldConversionPulseSystem _conversionPulse = default!;
    [Dependency] private RoundEndSystem _roundEnd = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedStunSystem _stun = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private NavMapSystem _navMap = default!;
    [Dependency] private ClockworkPinpointerSystem _pointers = default!;
    [Dependency] private GridPlacementSystem _placement = default!;
    [Dependency] private ClockworkItemEnchantSystem _itemEnchant = default!;
    [Dependency] private DisguiseSystem _disguise = default!;
    [Dependency] private SharedPointLightSystem _pointLight = default!;
    [Dependency] private SharedMapSystem _maps = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private EuiManager _euiManager = default!;
    [Dependency] private SharedPhysicsSystem _physics = default!;
    [Dependency] private ActionBlockerSystem _actionBlocker = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private ThrowingSystem _throwing = default!;
    [Dependency] private GameTicker _gameTicker = default!;
    [Dependency] private AlertLevelSystem _alertLevel = default!;
    [Dependency] private ClockworkCultistSystem _cultistSystem = default!;
    [Dependency] private SharedSunriseExpandingWaveSystem _expandingWave = default!;
    [Dependency] private ClockworkWaveSystem _clockworkWave = default!;
    [Dependency] private SharedContainerSystem _container = default!;

    [Dependency] private EntityQuery<TransformComponent> _xformQuery = default!;
    [Dependency] private EntityQuery<ClockworkCultistComponent> _cultistQuery = default!;
    [Dependency] private EntityQuery<MobStateComponent> _mobStateQuery = default!;
    [Dependency] private EntityQuery<ActiveItemEnchantComponent> _activeEnchantQuery = default!;
    [Dependency] private EntityQuery<EnchantableItemComponent> _enchantableQuery = default!;
    [Dependency] private EntityQuery<ClockworkPartComponent> _partQuery = default!;
    [Dependency] private EntityQuery<ClockworkShardComponent> _shardQuery = default!;
    [Dependency] private EntityQuery<HeartOfRatvarComponent> _heartQuery = default!;
    [Dependency] private EntityQuery<ArkOfClockworkJusticarComponent> _arkQuery = default!;
    [Dependency] private EntityQuery<MapGridComponent> _gridQuery = default!;
    [Dependency] private EntityQuery<PhysicsComponent> _physicsQuery = default!;
    [Dependency] private EntityQuery<GhostComponent> _ghostQuery = default!;



    private static readonly TimeSpan AltarConfirmationCheckInterval = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan PartBoundsCheckInterval = TimeSpan.FromSeconds(2.5);

    private readonly HashSet<EntityUid> _stationGridsBuffer = new();
    private readonly List<EntityCoordinates> _warpPointsBuffer = new();
    private readonly Dictionary<EntityUid, ConfirmSummonHeartEui> _activeAltarConfirmDialogs = new();
    private readonly List<EntityUid> _staleAltarDialogsBuffer = new();
    private TimeSpan _nextPartBoundsCheck = TimeSpan.Zero;
    private TimeSpan _nextAltarConfirmCheck;

    public override void Initialize()
    {
        base.Initialize();

        InitializeAltar();
        InitializeSeals();
        InitializeEnchants();
        InitializeArk();
        SubscribeLocalEvent<RatvarJusticiarComponent, TakeGhostRoleEvent>(OnTakeMarauderRole);
        InitializeSpeech();
        SubscribeLocalEvent<RatvarJusticiarComponent, RatvarConsumedEvent>(OnRatvarConsumed);
        SubscribeLocalEvent<SunriseAlertLevelChangedEvent>(OnApocalypseAlertChanged);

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
        RestoreApocalypseEnvironment(rule);
        if (rule.ActiveHeart is { } stoppedHeart)
            MarkRitualStopped(stoppedHeart);
        if (rule.ActiveArk is { } stoppedArk)
            MarkRitualStopped(stoppedArk);
        if (rule.ActiveRatvar is { } stoppedRatvar)
        {
            CloseMarauderRole(stoppedRatvar);
            StopRatvarSpeech(stoppedRatvar);

            MarkRitualStopped(stoppedRatvar);
            _ratvarJusticiar.SetEnabled((stoppedRatvar, null), false);
        }
        rule.ApocalypseActive = false;
        if (rule.ApocalypseOutcome == ClockworkApocalypseOutcome.None)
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
        return TerminatingOrDeleted(uid) || EntityManager.IsQueuedForDeletion(uid) || HasComp<ClockworkStoppedRitualComponent>(uid);
    }

    private void MarkRitualStopped(EntityUid uid)
    {
        if (!TerminatingOrDeleted(uid) && !EntityManager.IsQueuedForDeletion(uid))
            EnsureComp<ClockworkStoppedRitualComponent>(uid);
    }

    /// <summary>
    /// Откатывает только потерю отслеживаемого объекта. Сначала снимает ссылку, поэтому повторный вызов безопасен.
    /// </summary>
    private bool RollbackLostRitual(EntityUid uid)
    {
        if (_gameTicker.RunLevel == GameRunLevel.PostRound)
            return false;

        ClockworkCultRuleComponent? rule = null;
        var rules = EntityQueryEnumerator<ClockworkCultRuleComponent>();
        while (rules.MoveNext(out var ruleUid, out var candidate))
        {
            if (TerminatingOrDeleted(ruleUid) || EntityManager.IsQueuedForDeletion(ruleUid))
                continue;

            if (candidate.ActiveHeart == uid || candidate.ActiveArk == uid)
            {
                rule = candidate;
                break;
            }
        }

        if (rule == null || rule.Stage == ClockworkCultStage.HasRisen)
            return false;

        var wasHeart = rule.ActiveHeart == uid;
        rule.ActiveHeart = null;
        rule.ActiveArk = null;
        rule.RemainingSeals = ClockworkParts.Types.Count;
        rule.Stage = ClockworkCultStage.NeedHeart;
        var parts = EntityQueryEnumerator<ClockworkPartComponent>();
        while (parts.MoveNext(out var part, out _))
            QueueDel(part);

        _ruleSystem.NotifyCultists(Loc.GetString(wasHeart
            ? "clockwork-heart-destroyed-rollback"
            : "clockwork-ark-fallen-rollback"));
        RaiseNetworkEvent(new ClockworkApocalypseOverlayEvent(ClockworkWorldShaderPhase.None));
        _pointers.RefreshActive();
        return true;
    }

    private void OnRoundRestartCleanup(RoundRestartCleanupEvent ev)
    {
        var query = EntityQueryEnumerator<ClockworkCultRuleComponent>();
        while (query.MoveNext(out _, out var rule))
        {
            CancelRitualSequence(rule);
        }

        _nextPartBoundsCheck = TimeSpan.Zero;
        _nextAltarConfirmCheck = TimeSpan.Zero;
        _activeAltarConfirmDialogs.Clear();
        _staleAltarDialogsBuffer.Clear();
        _stationGridsBuffer.Clear();
        _warpPointsBuffer.Clear();
    }

    private void StopApocalypseAmbient(ClockworkCultRuleComponent rule)
    {
        rule.AwakeningStream = _audio.Stop(rule.AwakeningStream);
        rule.RevealStream = _audio.Stop(rule.RevealStream);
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
            _nextAltarConfirmCheck = curTime + AltarConfirmationCheckInterval;
            ValidateOpenAltarConfirmDialogs();
        }

        if (curTime >= _nextPartBoundsCheck)
        {
            _nextPartBoundsCheck = curTime + PartBoundsCheckInterval;
            CheckPartsStationBounds();
            _pointers.RefreshActive();
        }

        UpdateHearts(curTime);
        UpdateArks(curTime);
        UpdateRatvarSpeech(curTime);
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
