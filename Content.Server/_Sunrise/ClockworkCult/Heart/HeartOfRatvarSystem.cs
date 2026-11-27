using System.Linq;
using System.Numerics;
using Content.Server._Sunrise.AnnouncementSpeaker;
using Content.Server._Sunrise.ClockworkCult.GameRule;
using Content.Server._Sunrise.WorldConversion;
using Content.Server.Chat.Systems;
using Content.Server.EUI;
using Content.Server.Explosion.EntitySystems;
using Content.Server.Pinpointer;
using Content.Server.RoundEnd;
using Content.Shared._Sunrise.ClockworkCult;
using Content.Shared._Sunrise.ClockworkCult.Components;
using Content.Shared._Sunrise.Disguise;
using Content.Shared._Sunrise.ItemEnchant;
using Content.Shared.ActionBlocker;
using Content.Shared.Bible.Components;
using Content.Shared.Body.Components;
using Content.Shared.Body.Systems;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.Damage;
using Content.Shared.Damage.Systems;
using Content.Shared.Database;
using Content.Shared.Destructible;
using Content.Shared.DoAfter;
using Content.Shared.DragDrop;
using Content.Shared.Emp;
using Content.Shared.Examine;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Light.EntitySystems;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Movement.Pulling.Events;
using Content.Shared.Pinpointer;
using Content.Shared.Popups;
using Content.Shared.Silicons.Borgs.Components;
using Content.Shared.Station.Components;
using Content.Shared.StatusEffectNew;
using Content.Shared.Stunnable;
using Content.Shared.Throwing;
using Content.Shared.Verbs;
using Content.Shared.Warps;
using Robust.Server.GameObjects;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Server._Sunrise.ClockworkCult.Heart;

/// <summary>
/// Серверная система Сердца Ратвара: призыв на Алтаре, доставка трёх небесных деталей,
/// циклический заводной указатель, пульсы и чары Сердца, откат при разрушении и запуск Ковчега.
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
    [Dependency] private ItemEnchantSystem _itemEnchant = default!;
    [Dependency] private DisguiseSystem _disguise = default!;
    [Dependency] private SharedPointLightSystem _pointLight = default!;
    [Dependency] private SharedMapSystem _maps = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private AnnouncementSpeakerSystem _announcementSpeaker = default!;
    [Dependency] private EuiManager _euiManager = default!;
    [Dependency] private SharedPhysicsSystem _physics = default!;
    [Dependency] private ActionBlockerSystem _actionBlocker = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private ThrowingSystem _throwing = default!;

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
    [Dependency] private EntityQuery<MapGridComponent> _gridQuery = default!;
    [Dependency] private EntityQuery<PhysicsComponent> _physicsQuery = default!;

    private static readonly EntProtoId RatvarMobPrototype = "MobRatvarSpawn";
    private static readonly ProtoId<ReagentPrototype> EpinephrineReagent = "Epinephrine";

    private static readonly SoundSpecifier DisruptedSound = new SoundPathSpecifier("/Audio/_Sunrise/ClockworkCult/clockcult_gateway_disrupted.ogg", AudioParams.Default.WithVolume(-2f));
    private static readonly SoundSpecifier RatvarRisesSound = new SoundPathSpecifier("/Audio/_Sunrise/ClockworkCult/ratvar_rises.ogg");
    private static readonly SoundSpecifier HeartBeatSound = new SoundPathSpecifier("/Audio/_Sunrise/ClockworkCult/heart_beat.ogg");
    private static readonly SoundSpecifier ArkInvokeSound = new SoundPathSpecifier("/Audio/_Sunrise/ClockworkCult/invoke_general.ogg", AudioParams.Default.WithVolume(-6f));
    private static readonly SoundPathSpecifier ArkStage1LoopSound = new SoundPathSpecifier("/Audio/_Sunrise/ClockworkCult/clockcult_gateway_charging.ogg", AudioParams.Default.WithLoop(true).WithVolume(-10f));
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

    private static readonly ClockworkPartType[] PinpointerModes =
    {
        ClockworkPartType.Dial,
        ClockworkPartType.Upper,
        ClockworkPartType.Lower,
    };

    private static readonly TimeSpan PartBoundsCheckInterval = TimeSpan.FromSeconds(2.5);

    private readonly HashSet<EntityUid> _lookupBuffer = new();
    private readonly HashSet<EntityUid> _stationGridsBuffer = new();
    private readonly List<EntityCoordinates> _warpPointsBuffer = new();
    private readonly Dictionary<EntityUid, ConfirmSummonHeartEui> _activeAltarConfirmDialogs = new();
    private readonly List<EntityUid> _staleAltarDialogsBuffer = new();
    private TimeSpan _nextPartBoundsCheck = TimeSpan.Zero;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<ClockworkAltarComponent, InteractUsingEvent>(OnAltarInteractUsing);
        SubscribeLocalEvent<ClockworkAltarComponent, ComponentShutdown>(OnAltarShutdown);
        SubscribeLocalEvent<ClockworkAltarComponent, DestructionEventArgs>(OnAltarDestruction);

        SubscribeLocalEvent<ClockworkPartComponent, PullAttemptEvent>(OnPartPullAttempt);

        SubscribeLocalEvent<HeartOfRatvarComponent, InteractHandEvent>(OnHeartInteractHand);
        SubscribeLocalEvent<HeartOfRatvarComponent, InteractUsingEvent>(OnHeartInteractUsing);
        SubscribeLocalEvent<HeartOfRatvarComponent, DragDropTargetEvent>(OnHeartDragDropTarget);
        SubscribeLocalEvent<HeartOfRatvarComponent, InstallHeartPartDoAfterEvent>(OnHeartInstallPartDoAfter);
        SubscribeLocalEvent<HeartOfRatvarComponent, GetVerbsEvent<ActivationVerb>>(AddHeartVerbs);
        SubscribeLocalEvent<HeartOfRatvarComponent, ExaminedEvent>(OnHeartExamined);
        SubscribeLocalEvent<HeartOfRatvarComponent, DestructionEventArgs>(OnHeartDestruction);
        SubscribeLocalEvent<HeartOfRatvarComponent, ComponentShutdown>(OnHeartShutdown);

        SubscribeLocalEvent<ArkOfClockworkJusticarComponent, DestructionEventArgs>(OnArkDestruction);
        SubscribeLocalEvent<ArkOfClockworkJusticarComponent, ComponentShutdown>(OnArkShutdown);

        SubscribeLocalEvent<ClockworkPinpointerComponent, ActivateInWorldEvent>(
            OnPinpointerActivate,
            before: new[] { typeof(PinpointerSystem) });
        SubscribeLocalEvent<GetClockworkAltarLocationEvent>(OnGetAltarLocation);
    }

    private void OnGetAltarLocation(ref GetClockworkAltarLocationEvent args)
    {
        var location = FormattedMessage.RemoveMarkupOrThrow(_navMap.GetNearestBeaconString(args.Altar, onlyName: true));
        if (!string.IsNullOrWhiteSpace(location))
            args.Location = location;
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var curTime = _timing.CurTime;

        if (_activeAltarConfirmDialogs.Count > 0)
            ValidateOpenAltarConfirmDialogs();

        if (curTime >= _nextPartBoundsCheck)
        {
            _nextPartBoundsCheck = curTime + PartBoundsCheckInterval;
            CheckPartsStationBounds();
        }

        var heartQuery = EntityQueryEnumerator<HeartOfRatvarComponent, TransformComponent>();
        while (heartQuery.MoveNext(out var uid, out var heart, out var xform))
        {
            if (Paused(uid))
                continue;

            // Пока печать циферблата не снята, Сердце не тикает и не пульсирует (по DM).
            if (heart.CurseDial)
                continue;

            if (curTime >= heart.NextTick)
            {
                heart.NextTick = curTime + heart.TickInterval;
                if (!IsAudioStreamActive(heart.TickAudioStream))
                    heart.TickAudioStream = _audio.PlayPvs(heart.TickSound, uid, AudioParams.Default.WithMaxDistance(7f).WithRolloffFactor(2.5f))?.Entity;
            }

            if (curTime < heart.NextPulse)
                continue;

            heart.NextPulse = curTime + heart.PulseInterval;
            DoHeartPulse((uid, heart, xform));
        }

        var arkQuery = EntityQueryEnumerator<ArkOfClockworkJusticarComponent, TransformComponent>();
        while (arkQuery.MoveNext(out var arkUid, out var ark, out var arkXform))
        {
            if (Paused(arkUid) || ark.SummonComplete)
                continue;

            if (curTime >= ark.NextPulse)
            {
                ark.NextPulse = curTime + ark.PulseInterval;

                var cultists = EntityQueryEnumerator<ClockworkCultistComponent, TransformComponent>();
                while (cultists.MoveNext(out var cultistUid, out _, out var cultistXform))
                {
                    if (_mobStateQuery.TryGetComponent(cultistUid, out var mobState) && !_mobState.IsAlive(cultistUid, mobState))
                        continue;

                    if (_transform.InRange(cultistXform.Coordinates, arkXform.Coordinates, ark.PulseRange))
                        _damageable.TryChangeDamage(cultistUid, BasicPulseHealDamage, true);
                }

                _worldConversion.ConvertArea(arkXform.Coordinates, ark.PulseRange, "ClockworkWorldConversion");
                if (!IsAudioStreamActive(ark.PulseAudioStream))
                    ark.PulseAudioStream = _audio.PlayPvs(HeartBeatSound, arkUid, AudioParams.Default.WithMaxDistance(7f + ark.PulseRange))?.Entity;
            }

            var remaining = ark.CountdownEnd - curTime;
            var totalSeconds = ark.CountdownDuration.TotalSeconds;
            var elapsedSeconds = totalSeconds - remaining.TotalSeconds;

            if (remaining <= TimeSpan.Zero)
            {
                ark.SummonComplete = true;
                Dirty(arkUid, ark);
                StopArkSounds(ark);

                _audio.PlayGlobal(RatvarRisesSound, Filter.Broadcast(), false);
                _chat.DispatchGlobalAnnouncement(
                    Loc.GetString("clockwork-ratvar-has-risen-announcement"),
                    sender: Loc.GetString("clockwork-centcomm-paranormal-announcer"),
                    playDefault: false,
                    playTts: false,
                    colorOverride: Color.Gold);

                var coords = arkXform.Coordinates;
                QueueDel(arkUid);

                Spawn(RatvarMobPrototype, coords);

                var ev = new ClockworkRatvarSummonedEvent(coords);
                RaiseLocalEvent(ref ev);

                var rule = _ruleSystem.GetRule();
                if (rule != null)
                {
                    rule.Stage = ClockworkCultStage.HasRisen;
                }

                _roundEnd.EndRound(TimeSpan.FromSeconds(15));
                continue;
            }

            if (elapsedSeconds >= 60 && ark.ActivationStage < 2)
            {
                ark.ActivationStage = 2;
                Dirty(arkUid, ark);

                var stage2Msg = Loc.GetString("clockwork-ark-stage-2-announcement");
                _chat.DispatchGlobalAnnouncement(
                    stage2Msg,
                    sender: Loc.GetString("clockwork-centcomm-paranormal-announcer"),
                    playDefault: false,
                    playTts: false,
                    colorOverride: Color.Orange);
                _announcementSpeaker.DispatchAnnouncementToAllStations(stage2Msg, announcementSound: null);

                StartArkStageLoopSound((arkUid, ark), ArkStage2LoopSound);

                _pointLight.SetRadius(arkUid, 10f);
                _pointLight.SetEnergy(arkUid, 4.5f);
            }
            else if (elapsedSeconds >= 120 && ark.ActivationStage < 3)
            {
                ark.ActivationStage = 3;
                Dirty(arkUid, ark);

                var stage3Msg = Loc.GetString("clockwork-ark-stage-3-announcement");
                _chat.DispatchGlobalAnnouncement(
                    stage3Msg,
                    sender: Loc.GetString("clockwork-centcomm-paranormal-announcer"),
                    playDefault: false,
                    playTts: false,
                    colorOverride: Color.Red);
                _announcementSpeaker.DispatchAnnouncementToAllStations(stage3Msg, announcementSound: null);

                StartArkStageLoopSound((arkUid, ark), ArkStage3LoopSound);

                _pointLight.SetRadius(arkUid, 14f);
                _pointLight.SetEnergy(arkUid, 6.0f);
            }
        }
    }

    /// <summary>
    /// Выполняет один пульс Сердца: самолечение, визуальный эффект, звук, рост радиуса и эффект активной чары/конверсии.
    /// </summary>
    private void DoHeartPulse(Entity<HeartOfRatvarComponent, TransformComponent> ent)
    {
        var (uid, heart, xform) = ent;

        // Самолечение Сердца при каждом пульсе (по DM — до 300 HP).
        _damageable.TryChangeDamage(uid, heart.SelfHealDamage, ignoreResistances: true);

        heart.PulseCount++;
        var pulseRange = heart.CaptureRange;
        if (heart.CaptureRange < heart.MaxCaptureRange)
            heart.CaptureRange = MathF.Min(heart.MaxCaptureRange, heart.CaptureRange + heart.CaptureRangeStep);

        if (!IsAudioStreamActive(heart.PulseAudioStream))
            heart.PulseAudioStream = _audio.PlayPvs(heart.HeartBeatSound, uid, AudioParams.Default.WithMaxDistance(7f + pulseRange))?.Entity;
        Spawn(heart.PulseEffectPrototype, xform.Coordinates);

        if (_activeEnchantQuery.TryGetComponent(uid, out var activeEnchant))
        {
            heart.Overheated = true;

            if (activeEnchant.EnchantId == heart.EmpEnchantId)
            {
                var mapCoords = _transform.ToMapCoordinates(xform.Coordinates);
                _lookupBuffer.Clear();
                _lookup.GetEntitiesInRange(xform.Coordinates, pulseRange, _lookupBuffer);
                foreach (var entity in _lookupBuffer)
                {
                    if (_cultistQuery.HasComponent(entity) || _bibleUserQuery.HasComponent(entity))
                        continue;

                    _emp.TryEmpEffects(entity, 50000f, TimeSpan.FromSeconds(15), uid);
                }

                Spawn(SharedEmpSystem.EmpPulseEffectPrototype, mapCoords);
                _audio.PlayPvs(SharedEmpSystem.EmpSound, uid);
            }
            else if (activeEnchant.EnchantId == heart.HealEnchantId)
            {
                var cultists = EntityQueryEnumerator<ClockworkCultistComponent, TransformComponent>();
                while (cultists.MoveNext(out var cultistUid, out _, out var cultistXform))
                {
                    if (_mobStateQuery.TryGetComponent(cultistUid, out var mobState) && !_mobState.IsAlive(cultistUid, mobState))
                        continue;

                    if (!_transform.InRange(cultistXform.Coordinates, xform.Coordinates, pulseRange))
                        continue;

                    _damageable.TryChangeDamage(cultistUid, EnchantPulseHealDamage, true);

                    if (_bloodstreamQuery.TryGetComponent(cultistUid, out var bloodstream))
                    {
                        _bloodstream.TryModifyBleedAmount((cultistUid, bloodstream), -bloodstream.BleedAmount);
                        var solution = new Solution();
                        solution.AddReagent(EpinephrineReagent, 5);
                        _bloodstream.TryAddToBloodstream(cultistUid, solution);
                    }
                }
            }
            else if (activeEnchant.EnchantId == heart.StunEnchantId)
            {
                _lookupBuffer.Clear();
                _lookup.GetEntitiesInRange(xform.Coordinates, pulseRange, _lookupBuffer);
                foreach (var entity in _lookupBuffer)
                {
                    if (_cultistQuery.HasComponent(entity) || _bibleUserQuery.HasComponent(entity))
                        continue;

                    if (!_mobStateQuery.TryGetComponent(entity, out var mobState) || !_mobState.IsAlive(entity, mobState))
                        continue;

                    if (_borgQuery.HasComponent(entity))
                    {
                        _emp.TryEmpEffects(entity, 50000f, TimeSpan.FromSeconds(15), uid);
                        continue;
                    }

                    _stun.TryAddParalyzeDuration(entity, TimeSpan.FromSeconds(8));
                    _statusEffects.TryAddStatusEffectDuration(entity, heart.MutedStatusEffect, TimeSpan.FromSeconds(10));
                    _statusEffects.TryAddStatusEffectDuration(entity, heart.RatvarianLanguageStatusEffect, TimeSpan.FromSeconds(20));
                }
            }

            _itemEnchant.TryDisenchant((uid, activeEnchant));
        }
        else
        {
            // Обычный пульс остужает перегрев, конвертирует окружение и слегка лечит культистов.
            heart.Overheated = false;

            _worldConversion.ConvertArea(xform.Coordinates, pulseRange, heart.ConversionMap);

            var cultists = EntityQueryEnumerator<ClockworkCultistComponent, TransformComponent>();
            while (cultists.MoveNext(out var cultistUid, out _, out var cultistXform))
            {
                if (_mobStateQuery.TryGetComponent(cultistUid, out var mobState) && !_mobState.IsAlive(cultistUid, mobState))
                    continue;

                if (_transform.InRange(cultistXform.Coordinates, xform.Coordinates, pulseRange))
                    _damageable.TryChangeDamage(cultistUid, BasicPulseHealDamage, true);
            }
        }

        Dirty(uid, heart);
    }

    #region Призыв Сердца Ратвара на Алтаре Верующих

    private void OnAltarInteractUsing(Entity<ClockworkAltarComponent> altar, ref InteractUsingEvent args)
    {
        if (args.Handled)
            return;

        if (!_shardQuery.HasComponent(args.Used) || _activeEnchantQuery.HasComponent(args.Used))
            return;

        if (!_cultistQuery.HasComponent(args.User))
            return;

        args.Handled = true;
        TryRequestSummonHeartOnAltar(altar, args.Used, args.User);
    }

    /// <summary>
    /// Проверяет, открыто ли на Алтаре окно подтверждения призыва Сердца.
    /// </summary>
    public bool HasOpenConfirmDialog(EntityUid altarUid) => _activeAltarConfirmDialogs.ContainsKey(altarUid);

    /// <summary>
    /// Возвращает активный EUI-диалог подтверждения призыва Сердца для Алтаря, если он открыт.
    /// </summary>
    public ConfirmSummonHeartEui? GetOpenConfirmDialog(EntityUid altarUid) => _activeAltarConfirmDialogs.GetValueOrDefault(altarUid);

    /// <summary>
    /// Принудительно закрывает открытое окно подтверждения призыва Сердца на Алтаре.
    /// </summary>
    public void ForceCloseAltarConfirmDialog(EntityUid altarUid)
    {
        if (_activeAltarConfirmDialogs.Remove(altarUid, out var eui))
            eui.ForceClose();
    }

    private void OnAltarShutdown(Entity<ClockworkAltarComponent> ent, ref ComponentShutdown args)
    {
        ForceCloseAltarConfirmDialog(ent.Owner);
    }

    private void OnAltarDestruction(Entity<ClockworkAltarComponent> ent, ref DestructionEventArgs args)
    {
        ForceCloseAltarConfirmDialog(ent.Owner);
    }

    private void ValidateOpenAltarConfirmDialogs()
    {
        _staleAltarDialogsBuffer.Clear();
        foreach (var (altarUid, eui) in _activeAltarConfirmDialogs)
        {
            if (!TryComp<ClockworkAltarComponent>(altarUid, out var altar) ||
                eui.Player?.AttachedEntity != eui.UserUid ||
                !CanSummonHeartOnAltar((altarUid, altar), eui.ShardUid, eui.UserUid, quiet: true))
            {
                _staleAltarDialogsBuffer.Add(altarUid);
            }
        }

        foreach (var altarUid in _staleAltarDialogsBuffer)
        {
            ForceCloseAltarConfirmDialog(altarUid);
        }
    }

    /// <summary>
    /// Открывает окно подтверждения призыва Сердца Ратвара при применении Странного осколка на Алтарь.
    /// </summary>
    public bool TryRequestSummonHeartOnAltar(Entity<ClockworkAltarComponent> altar, EntityUid shard, EntityUid user)
    {
        if (!CanSummonHeartOnAltar(altar, shard, user))
            return false;

        if (_activeAltarConfirmDialogs.TryGetValue(altar.Owner, out var existing))
        {
            if (existing.Player?.AttachedEntity == existing.UserUid &&
                CanSummonHeartOnAltar(altar, existing.ShardUid, existing.UserUid, quiet: true))
            {
                return false;
            }

            ForceCloseAltarConfirmDialog(altar.Owner);
        }

        if (!TryComp<ActorComponent>(user, out var actor))
            return false;

        var eui = new ConfirmSummonHeartEui(altar.Owner, shard, user, this);
        _activeAltarConfirmDialogs[altar.Owner] = eui;
        _euiManager.OpenEui(eui, actor.PlayerSession);
        return true;
    }

    public bool CanSummonHeartOnAltar(Entity<ClockworkAltarComponent> altar, EntityUid shard, EntityUid user, bool quiet = false)
    {
        if (!altar.Owner.IsValid() || TerminatingOrDeleted(altar.Owner) || EntityManager.IsQueuedForDeletion(altar.Owner))
            return false;

        if (!user.IsValid() || TerminatingOrDeleted(user) || EntityManager.IsQueuedForDeletion(user))
            return false;

        if (!_cultistQuery.HasComponent(user))
            return false;

        if (!_mobState.IsAlive(user) || !_actionBlocker.CanInteract(user, altar.Owner))
            return false;

        if (TerminatingOrDeleted(shard) || EntityManager.IsQueuedForDeletion(shard))
            return false;

        if (!_shardQuery.HasComponent(shard) || _activeEnchantQuery.HasComponent(shard))
            return false;

        if (!_hands.IsHolding(user, shard))
            return false;

        var rule = _ruleSystem.GetRule();
        if (rule == null || rule.Stage != ClockworkCultStage.NeedHeart)
            return false;

        if (HasActiveHeart(rule))
        {
            if (!quiet)
                _popup.PopupEntity(Loc.GetString("clockwork-altar-heart-already-exists"), altar.Owner, user, PopupType.MediumCaution);
            return false;
        }

        if (!_xformQuery.TryGetComponent(altar.Owner, out var altarXform))
            return false;

        if (!_xformQuery.TryGetComponent(user, out var userXform) ||
            !_transform.InRange(altarXform.Coordinates, userXform.Coordinates, 2.5f))
        {
            return false;
        }

        if (!altarXform.Anchored)
        {
            if (!quiet)
                _popup.PopupEntity(Loc.GetString("clockwork-altar-not-anchored"), altar.Owner, user, PopupType.MediumCaution);
            return false;
        }

        if (_disguise.IsDisguised(altar.Owner))
            return false;

        if (!_xformQuery.TryGetComponent(shard, out var shardXform) ||
            !_transform.InRange(altarXform.Coordinates, shardXform.Coordinates, 2.5f))
        {
            return false;
        }

        var inZone = rule.RitualZones.Count == 0 ||
                     rule.RitualZones.Any(z => _transform.InRange(z.Coords, altarXform.Coordinates, 10f));

        if (!inZone)
        {
            if (!quiet)
            {
                var zones = string.Join(", ", rule.RitualZones.Select(z => z.Name));
                _popup.PopupEntity(Loc.GetString("clockwork-altar-not-in-zone", ("zones", zones)), altar.Owner, user, PopupType.MediumCaution);
            }
            return false;
        }

        if (!IsAltarAreaClear3x3(altar.Owner, altarXform))
        {
            if (!quiet)
                _popup.PopupEntity(Loc.GetString("clockwork-altar-area-blocked"), altar.Owner, user, PopupType.MediumCaution);
            return false;
        }

        return true;
    }

    /// <summary>
    /// Проверяет, что квадрат 3×3 вокруг Алтаря целиком лежит на гриде и не содержит плотных закреплённых препятствий.
    /// </summary>
    private bool IsAltarAreaClear3x3(EntityUid altarUid, TransformComponent altarXform)
    {
        if (altarXform.GridUid is not { } gridUid || !_gridQuery.TryGetComponent(gridUid, out var grid))
            return false;

        var centerTile = _maps.CoordinatesToTile(gridUid, grid, altarXform.Coordinates);

        for (var dx = -1; dx <= 1; dx++)
        {
            for (var dy = -1; dy <= 1; dy++)
            {
                var indices = centerTile + new Vector2i(dx, dy);
                var tileRef = _maps.GetTileRef(gridUid, grid, indices);
                if (tileRef.Tile.IsEmpty)
                    return false;

                var anchored = _maps.GetAnchoredEntities(gridUid, grid, indices);
                while (anchored.MoveNext(out var ent))
                {
                    if (ent == altarUid)
                        continue;

                    if (_physicsQuery.TryGetComponent(ent, out var phys) && phys.Hard && phys.CanCollide)
                        return false;
                }
            }
        }

        return true;
    }

    /// <summary>
    /// Завершает призыв Сердца после подтверждения в диалоге: повторно проверяет условия и поглощает осколок.
    /// </summary>
    public bool TryCompleteSummonHeartWithShard(EntityUid altarUid, EntityUid shardUid, EntityUid user, ConfirmSummonHeartEui? eui = null)
    {
        if (eui == null || (_activeAltarConfirmDialogs.TryGetValue(altarUid, out var active) && ReferenceEquals(active, eui)))
            _activeAltarConfirmDialogs.Remove(altarUid);

        if (!TryComp<ClockworkAltarComponent>(altarUid, out var altar))
            return false;

        if (!CanSummonHeartOnAltar((altarUid, altar), shardUid, user))
            return false;

        DoSummonHeart((altarUid, altar), shardUid);
        return true;
    }

    /// <summary>
    /// Снимает блокировку диалога при отмене призыва Сердца.
    /// </summary>
    public void OnSummonHeartCancelled(EntityUid altarUid, EntityUid user, ConfirmSummonHeartEui? eui = null, bool showPopup = true)
    {
        if (eui == null || (_activeAltarConfirmDialogs.TryGetValue(altarUid, out var active) && ReferenceEquals(active, eui)))
            _activeAltarConfirmDialogs.Remove(altarUid);

        if (showPopup && !Deleted(altarUid) && !Deleted(user))
            _popup.PopupEntity(Loc.GetString("clockwork-altar-confirm-cancelled"), altarUid, user);
    }

    private void DoSummonHeart(Entity<ClockworkAltarComponent> altar, EntityUid shardUid)
    {
        var rule = _ruleSystem.GetRule();
        if (rule == null || rule.Stage != ClockworkCultStage.NeedHeart || HasActiveHeart(rule))
            return;

        ForceCloseAltarConfirmDialog(altar.Owner);

        var coords = Transform(altar.Owner).Coordinates;
        var heartProto = altar.Comp.HeartPrototype;
        var pinpointerProto = altar.Comp.PinpointerPrototype;
        var pinpointerCount = Math.Max(0, altar.Comp.PinpointerSpawnCount);

        Spawn(altar.Comp.ReconstructEffectPrototype, coords);
        if (altar.Comp.SummonHeartSound != null)
            _audio.PlayPvs(altar.Comp.SummonHeartSound, coords, AudioParams.Default.WithMaxDistance(7f));

        PushEntitiesOutOfHeartZone(coords, altar.Owner, shardUid);

        QueueDel(shardUid);
        QueueDel(altar.Owner);

        var heartUid = Spawn(heartProto, coords);
        rule.ActiveHeart = heartUid;
        rule.RemainingSeals = 3;
        rule.Stage = ClockworkCultStage.BreakSeals;

        if (_heartQuery.TryGetComponent(heartUid, out var heartComp))
            SpawnCelestialParts(coords, heartComp);

        for (var i = 0; i < pinpointerCount; i++)
        {
            var angle = MathF.Tau * i / Math.Max(1, pinpointerCount);
            var offset = new Vector2(MathF.Cos(angle), MathF.Sin(angle));
            Spawn(pinpointerProto, coords.Offset(offset));
        }

        var location = FormattedMessage.RemoveMarkupOrThrow(_navMap.GetNearestBeaconString(_transform.ToMapCoordinates(coords), true));
        if (string.IsNullOrWhiteSpace(location))
            location = Loc.GetString("clockwork-location-unknown");

        _chat.DispatchGlobalAnnouncement(
            Loc.GetString("clockwork-altar-summon-heart-announcement", ("location", location)),
            sender: Loc.GetString("clockwork-centcomm-paranormal-announcer"),
            playDefault: true,
            colorOverride: Color.Gold);

        _ruleSystem.NotifyCultists(Loc.GetString("clockwork-heart-summoned-cult-notice"));
    }

    /// <summary>
    /// Выталкивает неприкреплённые сущности из 3×3 зоны коллайдера Сердца при его появлении,
    /// чтобы никто не застрял в <see cref="BodyType.Static"/>, а живые не-культисты были сбиты с ног.
    /// </summary>
    private void PushEntitiesOutOfHeartZone(EntityCoordinates heartCoords, EntityUid altarUid, EntityUid shardUid)
    {
        if (!_xformQuery.TryGetComponent(altarUid, out var altarXform))
            return;

        var heartMapCoords = _transform.ToMapCoordinates(heartCoords);
        var heartWorldPos = heartMapCoords.Position;
        var altarParent = altarXform.ParentUid;
        var gridUid = altarXform.GridUid;
        MapGridComponent? grid = null;
        if (gridUid != null)
            _gridQuery.TryGetComponent(gridUid.Value, out grid);

        _lookupBuffer.Clear();
        _lookup.GetEntitiesInRange(heartCoords, 2.2f, _lookupBuffer, LookupFlags.Dynamic | LookupFlags.Sundries);

        foreach (var ent in _lookupBuffer)
        {
            if (ent == altarUid || ent == shardUid || TerminatingOrDeleted(ent) || EntityManager.IsQueuedForDeletion(ent))
                continue;

            if (!_xformQuery.TryGetComponent(ent, out var entXform) || entXform.Anchored || entXform.ParentUid != altarParent)
                continue;

            if (!_physicsQuery.TryGetComponent(ent, out var entPhys) || entPhys.BodyType == BodyType.Static)
                continue;

            var delta = _transform.GetWorldPosition(entXform) - heartWorldPos;
            if (MathF.Abs(delta.X) >= 1.85f || MathF.Abs(delta.Y) >= 1.85f)
                continue;

            var baseDir = delta.LengthSquared() > 0.001f
                ? Vector2.Normalize(delta)
                : new Vector2(0f, -1f);

            var chosenDir = baseDir;
            var chosenOffset = ScaleToOutsideHeartBox(baseDir);

            if (gridUid != null && grid != null)
            {
                for (var step = 0; step < 8; step++)
                {
                    var angleOffset = step switch
                    {
                        0 => 0f,
                        1 => MathF.PI / 4f,
                        2 => -MathF.PI / 4f,
                        3 => MathF.PI / 2f,
                        4 => -MathF.PI / 2f,
                        5 => 3f * MathF.PI / 4f,
                        6 => -3f * MathF.PI / 4f,
                        _ => MathF.PI,
                    };

                    var candidateDir = new Angle(angleOffset).RotateVec(baseDir);
                    var candidateOffset = ScaleToOutsideHeartBox(candidateDir);
                    var candidateTile = _maps.CoordinatesToTile(gridUid.Value, grid, heartCoords.Offset(candidateOffset));
                    var tileRef = _maps.GetTileRef(gridUid.Value, grid, candidateTile);
                    if (tileRef.Tile.IsEmpty)
                        continue;

                    var blocked = false;
                    var anchored = _maps.GetAnchoredEntities(gridUid.Value, grid, candidateTile);
                    while (anchored.MoveNext(out var anchoredUid))
                    {
                        if (_physicsQuery.TryGetComponent(anchoredUid, out var anchoredPhys) &&
                            anchoredPhys.Hard &&
                            anchoredPhys.CanCollide)
                        {
                            blocked = true;
                            break;
                        }
                    }

                    if (!blocked)
                    {
                        chosenDir = candidateDir;
                        chosenOffset = candidateOffset;
                        break;
                    }
                }
            }

            _transform.SetCoordinates(ent, heartCoords.Offset(chosenOffset));
            _physics.SetLinearVelocity(ent, Vector2.Zero, body: entPhys);

            if (_mobStateQuery.TryGetComponent(ent, out var mobState) &&
                _mobState.IsAlive(ent, mobState) &&
                !_cultistQuery.HasComponent(ent))
            {
                _throwing.TryThrow(ent, chosenDir * 1.5f, baseThrowSpeed: 5f, playSound: false, doSpin: false);
                _stun.TryKnockdown(ent, TimeSpan.FromSeconds(6), force: true);
                _popup.PopupEntity(Loc.GetString("clockwork-heart-push-back"), ent, ent, PopupType.LargeCaution);
            }
        }
    }

    private static Vector2 ScaleToOutsideHeartBox(Vector2 dir)
    {
        var maxAxis = MathF.Max(MathF.Abs(dir.X), MathF.Abs(dir.Y));
        return maxAxis > 0.001f
            ? dir * (2.05f / maxAxis)
            : new Vector2(0f, -2.05f);
    }

    private bool HasActiveHeart(ClockworkCultRuleComponent rule)
    {
        if (rule.ActiveHeart is { } activeHeart &&
            !TerminatingOrDeleted(activeHeart) &&
            !EntityManager.IsQueuedForDeletion(activeHeart) &&
            _heartQuery.HasComponent(activeHeart))
        {
            return true;
        }

        var query = EntityQueryEnumerator<HeartOfRatvarComponent>();
        while (query.MoveNext(out var uid, out _))
        {
            if (!TerminatingOrDeleted(uid) && !EntityManager.IsQueuedForDeletion(uid))
                return true;
        }

        return false;
    }

    private void SpawnCelestialParts(EntityCoordinates heartCoords, HeartOfRatvarComponent heart)
    {
        var stationGrid = _transform.GetGrid(heartCoords);
        var warpPoints = new List<EntityCoordinates>();

        var warpQuery = EntityQueryEnumerator<WarpPointComponent, TransformComponent>();
        while (warpQuery.MoveNext(out _, out var warp, out var warpXform))
        {
            if (warp.Location == null)
                continue;

            if (stationGrid != null && warpXform.GridUid != stationGrid)
                continue;

            var dist = (warpXform.Coordinates.Position - heartCoords.Position).Length();
            if (dist > 15f)
                warpPoints.Add(warpXform.Coordinates);
        }

        if (warpPoints.Count < 3)
        {
            var fallbackQuery = EntityQueryEnumerator<WarpPointComponent, TransformComponent>();
            while (fallbackQuery.MoveNext(out _, out var warp, out var warpXform))
            {
                if (warp.Location != null && (stationGrid == null || warpXform.GridUid == stationGrid))
                    warpPoints.Add(warpXform.Coordinates);
            }
        }

        _random.Shuffle(warpPoints);

        var pos1 = warpPoints.Count > 0 ? warpPoints[0] : heartCoords.Offset(new Vector2(-15, 0));
        var pos2 = warpPoints.Count > 1 ? warpPoints[1] : heartCoords.Offset(new Vector2(15, 0));
        var pos3 = warpPoints.Count > 2 ? warpPoints[2] : heartCoords.Offset(new Vector2(0, 15));

        Spawn(heart.SealDialPrototype, pos1);
        Spawn(heart.SealUpperPrototype, pos2);
        Spawn(heart.SealLowerPrototype, pos3);
    }

    #endregion

    #region Защита и анти-софтлок небесных деталей

    private void OnPartPullAttempt(Entity<ClockworkPartComponent> ent, ref PullAttemptEvent args)
    {
        if (args.PulledUid != ent.Owner)
            return;

        if (_cultistQuery.HasComponent(args.PullerUid))
            return;

        args.Cancelled = true;
        _damageable.TryChangeDamage(args.PullerUid, ent.Comp.NonCultistBurnDamage, origin: ent.Owner);
        _popup.PopupEntity(Loc.GetString("clockwork-part-non-cultist-burn"), ent.Owner, args.PullerUid, PopupType.LargeCaution);
    }

    /// <summary>
    /// Возвращает неустановленные небесные детали на случайный WarpPoint станции, если они покинули грид (космос/nullspace).
    /// </summary>
    public void CheckPartsStationBounds()
    {
        var anyParts = EntityQueryEnumerator<ClockworkPartComponent>();
        if (!anyParts.MoveNext(out _, out _))
            return;

        _stationGridsBuffer.Clear();
        var stationQuery = EntityQueryEnumerator<StationDataComponent>();
        while (stationQuery.MoveNext(out _, out var stationData))
        {
            foreach (var grid in stationData.Grids)
            {
                _stationGridsBuffer.Add(grid);
            }
        }

        // Фолбэк для тестовых карт без StationDataComponent: считаем валидным грид активного Сердца.
        if (_stationGridsBuffer.Count == 0)
        {
            var heartQuery = EntityQueryEnumerator<HeartOfRatvarComponent, TransformComponent>();
            while (heartQuery.MoveNext(out _, out _, out var heartXform))
            {
                if (heartXform.GridUid is { } heartGrid)
                    _stationGridsBuffer.Add(heartGrid);
            }
        }

        if (_stationGridsBuffer.Count == 0)
            return;

        var returnedAny = false;
        var partQuery = EntityQueryEnumerator<ClockworkPartComponent, TransformComponent>();
        while (partQuery.MoveNext(out var uid, out var part, out var xform))
        {
            if (Paused(uid) || TerminatingOrDeleted(uid) || EntityManager.IsQueuedForDeletion(uid))
                continue;

            if (xform.GridUid is { } partGrid && _stationGridsBuffer.Contains(partGrid))
                continue;

            if (!TryPickStationReturnCoords(out var returnCoords))
                continue;

            _transform.SetCoordinates(uid, returnCoords);
            if (_physicsQuery.TryGetComponent(uid, out var physics))
            {
                _physics.SetLinearVelocity(uid, Vector2.Zero, body: physics);
                _physics.SetAngularVelocity(uid, 0f, body: physics);
            }

            returnedAny = true;
        }

        if (returnedAny)
            UpdateAllPinpointers();
    }

    private bool TryPickStationReturnCoords(out EntityCoordinates coords)
    {
        _warpPointsBuffer.Clear();
        var warpQuery = EntityQueryEnumerator<WarpPointComponent, TransformComponent>();
        while (warpQuery.MoveNext(out _, out var warp, out var warpXform))
        {
            if (warp.Location == null || warpXform.GridUid == null)
                continue;

            if (_stationGridsBuffer.Contains(warpXform.GridUid.Value))
                _warpPointsBuffer.Add(warpXform.Coordinates);
        }

        if (_warpPointsBuffer.Count > 0)
        {
            coords = _random.Pick(_warpPointsBuffer);
            return true;
        }

        var heartQuery = EntityQueryEnumerator<HeartOfRatvarComponent, TransformComponent>();
        if (heartQuery.MoveNext(out _, out _, out var heartXform) && heartXform.GridUid != null)
        {
            coords = heartXform.Coordinates;
            return true;
        }

        coords = default;
        return false;
    }

    #endregion

    #region Установка небесных деталей в Сердце Ратвара и запуск Ковчега

    private void OnHeartDragDropTarget(Entity<HeartOfRatvarComponent> heart, ref DragDropTargetEvent args)
    {
        if (args.Handled)
            return;

        if (!_partQuery.TryGetComponent(args.Dragged, out var part) || part.PartType != ClockworkPartType.Dial)
            return;

        if (TryStartInstallPart(heart, (args.Dragged, part), args.User))
            args.Handled = true;
    }

    private void OnHeartInteractUsing(Entity<HeartOfRatvarComponent> heart, ref InteractUsingEvent args)
    {
        if (args.Handled)
            return;

        // Установка верхней или нижней детали (из рук).
        if (_partQuery.TryGetComponent(args.Used, out var part))
        {
            if (TryStartInstallPart(heart, (args.Used, part), args.User))
                args.Handled = true;
            return;
        }

        // Ручной запуск Ковчега Странным осколком за 250 энергии.
        if (_shardQuery.HasComponent(args.Used))
        {
            if (TryActivateArkWithShard(heart, args.Used, args.User))
                args.Handled = true;
        }
    }

    public bool TryStartInstallPart(Entity<HeartOfRatvarComponent> heart, Entity<ClockworkPartComponent> part, EntityUid user)
    {
        if (!CanStartInstallPart(heart, part, user))
            return false;

        DoStartInstallPart(heart, part, user);
        return true;
    }

    public bool CanStartInstallPart(Entity<HeartOfRatvarComponent> heart, Entity<ClockworkPartComponent> part, EntityUid user, bool quiet = false)
    {
        if (!_cultistQuery.HasComponent(user))
            return false;

        if (Deleted(part.Owner))
            return false;

        switch (part.Comp.PartType)
        {
            case ClockworkPartType.Dial:
                if (!heart.Comp.CurseDial)
                {
                    if (!quiet)
                        _popup.PopupEntity(Loc.GetString("clockwork-seal-already-broken"), heart.Owner, user, PopupType.MediumCaution);
                    return false;
                }

                if (_xformQuery.TryGetComponent(heart.Owner, out var heartXform) &&
                    _xformQuery.TryGetComponent(part.Owner, out var partXform) &&
                    !_transform.InRange(partXform.Coordinates, heartXform.Coordinates, heart.Comp.DialInstallRange))
                {
                    return false;
                }
                return true;

            case ClockworkPartType.Upper:
                if (heart.Comp.CurseDial)
                {
                    if (!quiet)
                        _popup.PopupEntity(Loc.GetString("clockwork-heart-dial-required"), heart.Owner, user, PopupType.MediumCaution);
                    return false;
                }

                if (!heart.Comp.CurseUpper)
                {
                    if (!quiet)
                        _popup.PopupEntity(Loc.GetString("clockwork-seal-already-broken"), heart.Owner, user, PopupType.MediumCaution);
                    return false;
                }
                return true;

            case ClockworkPartType.Lower:
                if (heart.Comp.CurseDial)
                {
                    if (!quiet)
                        _popup.PopupEntity(Loc.GetString("clockwork-heart-dial-required"), heart.Owner, user, PopupType.MediumCaution);
                    return false;
                }

                if (!heart.Comp.CurseLower)
                {
                    if (!quiet)
                        _popup.PopupEntity(Loc.GetString("clockwork-seal-already-broken"), heart.Owner, user, PopupType.MediumCaution);
                    return false;
                }
                return true;

            default:
                return false;
        }
    }

    private void DoStartInstallPart(Entity<HeartOfRatvarComponent> heart, Entity<ClockworkPartComponent> part, EntityUid user)
    {
        var doAfterArgs = new DoAfterArgs(
            EntityManager,
            user,
            part.Comp.InstallDelay,
            new InstallHeartPartDoAfterEvent(),
            heart.Owner,
            target: heart.Owner,
            used: part.Owner)
        {
            BreakOnMove = true,
            BreakOnDamage = true,
            NeedHand = part.Comp.PartType != ClockworkPartType.Dial,
            DistanceThreshold = part.Comp.PartType == ClockworkPartType.Dial ? 3.5f : null,
            DuplicateCondition = DuplicateConditions.None,
        };

        if (_doAfter.TryStartDoAfter(doAfterArgs))
            _popup.PopupEntity(Loc.GetString("clockwork-heart-install-part-doafter"), heart.Owner, user);
    }

    private void OnHeartInstallPartDoAfter(Entity<HeartOfRatvarComponent> heart, ref InstallHeartPartDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled || args.Used == null)
            return;

        if (!_partQuery.TryGetComponent(args.Used.Value, out var part))
            return;

        args.Handled = true;
        TryCompleteInstallPart(heart, (args.Used.Value, part), args.User);
    }

    public bool TryCompleteInstallPart(Entity<HeartOfRatvarComponent> heart, Entity<ClockworkPartComponent> part, EntityUid user)
    {
        if (!CanStartInstallPart(heart, part, user))
            return false;

        DoInstallPart(heart, part, user);
        return true;
    }

    private void DoInstallPart(Entity<HeartOfRatvarComponent> heart, Entity<ClockworkPartComponent> part, EntityUid user)
    {
        var partType = part.Comp.PartType;
        var curTime = _timing.CurTime;

        switch (partType)
        {
            case ClockworkPartType.Dial:
                heart.Comp.CurseDial = false;
                heart.Comp.NextPulse = curTime + heart.Comp.PulseInterval;
                heart.Comp.NextTick = curTime + heart.Comp.TickInterval;
                break;
            case ClockworkPartType.Upper:
                heart.Comp.CurseUpper = false;
                break;
            case ClockworkPartType.Lower:
                heart.Comp.CurseLower = false;
                break;
        }

        Dirty(heart.Owner, heart.Comp);
        QueueDel(part.Owner);

        _audio.PlayPvs(heart.Comp.PartInstallSound, heart.Owner);
        _popup.PopupEntity(Loc.GetString("clockwork-heart-part-installed"), heart.Owner, user);

        var remaining = heart.Comp.TotalCurses;
        var rule = _ruleSystem.GetRule();
        if (rule != null)
        {
            rule.RemainingSeals = remaining;
            if (partType == ClockworkPartType.Dial)
                _ruleSystem.CheckCrewReveal(rule, _ruleSystem.GetAliveCultistsCount(), force: true);
        }

        if (remaining > 0)
        {
            _ruleSystem.NotifyCultists(Loc.GetString("clockwork-seals-remaining", ("count", remaining)));
        }
        else
        {
            if (rule != null && rule.Stage < ClockworkCultStage.NeedsSummoning)
                rule.Stage = ClockworkCultStage.NeedsSummoning;

            _ruleSystem.NotifyCultists(Loc.GetString("clockwork-all-seals-broken"));
        }

        UpdateAllPinpointers();
    }

    public bool TryActivateArkWithShard(Entity<HeartOfRatvarComponent> heart, EntityUid shard, EntityUid user)
    {
        if (!CanActivateArkWithShard(heart, shard, user))
            return false;

        DoActivateArkWithShard(heart, shard);
        return true;
    }

    public bool CanActivateArkWithShard(Entity<HeartOfRatvarComponent> heart, EntityUid shard, EntityUid user, bool quiet = false)
    {
        if (!_cultistQuery.HasComponent(user))
            return false;

        if (!_shardQuery.HasComponent(shard) || heart.Comp.Summoning)
            return false;

        if (heart.Comp.TotalCurses > 0)
        {
            if (!quiet)
                _popup.PopupEntity(Loc.GetString("clockwork-cannot-summon-seals-active"), heart.Owner, user, PopupType.MediumCaution);
            return false;
        }

        var rule = _ruleSystem.GetRule();
        if (rule == null || rule.Stage < ClockworkCultStage.NeedsSummoning)
        {
            if (!quiet)
                _popup.PopupEntity(Loc.GetString("clockwork-heart-summon-too-early"), heart.Owner, user, PopupType.MediumCaution);
            return false;
        }

        if (rule.ClockworkPower < heart.Comp.SummonArkPowerCost)
        {
            if (!quiet)
                _popup.PopupEntity(Loc.GetString("clockwork-heart-summon-no-power", ("cost", heart.Comp.SummonArkPowerCost)), heart.Owner, user, PopupType.MediumCaution);
            return false;
        }

        return true;
    }

    private void DoActivateArkWithShard(Entity<HeartOfRatvarComponent> heart, EntityUid shard)
    {
        var rule = _ruleSystem.GetRule();
        if (rule == null)
            return;

        _ruleSystem.AdjustClockworkPower(-heart.Comp.SummonArkPowerCost, rule);
        heart.Comp.Summoning = true;
        Dirty(heart.Owner, heart.Comp);

        QueueDel(shard);

        if (_xformQuery.TryGetComponent(heart.Owner, out var heartXform))
            TransformHeartToArk((heart.Owner, heart.Comp, heartXform));
    }

    public void TransformHeartToArk(Entity<HeartOfRatvarComponent, TransformComponent> ent)
    {
        var (heartUid, heartComp, heartXform) = ent;
        StopHeartSounds(heartComp);
        var coords = heartXform.Coordinates;
        var arkProto = heartComp.ArkPrototype;
        QueueDel(heartUid);

        var ark = Spawn(arkProto, coords);
        var arkComp = EnsureComp<ArkOfClockworkJusticarComponent>(ark);
        arkComp.CountdownEnd = _timing.CurTime + arkComp.CountdownDuration;
        arkComp.NextPulse = _timing.CurTime + arkComp.PulseInterval;
        arkComp.ActivationStage = 1;
        Dirty(ark, arkComp);

        var rule = _ruleSystem.GetRule();
        if (rule != null)
        {
            rule.ActiveHeart = null;
            rule.Stage = ClockworkCultStage.NeedsSummoning;
        }

        var location = FormattedMessage.RemoveMarkupOrThrow(_navMap.GetNearestBeaconString(_transform.ToMapCoordinates(coords), true));
        if (string.IsNullOrWhiteSpace(location))
            location = Loc.GetString("clockwork-location-unknown");

        var arkAnnouncement = Loc.GetString("clockwork-ark-summoning-started-announcement", ("location", location));
        _chat.DispatchGlobalAnnouncement(
            arkAnnouncement,
            sender: Loc.GetString("clockwork-centcomm-paranormal-announcer"),
            playDefault: false,
            playTts: false,
            colorOverride: Color.Orange);
        _announcementSpeaker.DispatchAnnouncementToAllStations(
            arkAnnouncement,
            announcementSound: null);

        _audio.PlayGlobal(ArkInvokeSound, Filter.Broadcast(), false);
        StartArkStageLoopSound((ark, arkComp), ArkStage1LoopSound);
        _ruleSystem.NotifyCultists(Loc.GetString("clockwork-summoning-ritual-begun"));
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
    }

    private void StartArkStageLoopSound(Entity<ArkOfClockworkJusticarComponent> ark, SoundSpecifier sound)
    {
        if (ark.Comp.StageAudioStream != null)
            ark.Comp.StageAudioStream = _audio.Stop(ark.Comp.StageAudioStream);

        var stream = _audio.PlayGlobal(sound, Filter.Broadcast(), true);
        ark.Comp.StageAudioStream = stream?.Entity;
    }

    private void StopArkSounds(ArkOfClockworkJusticarComponent ark)
    {
        if (ark.StageAudioStream != null)
            ark.StageAudioStream = _audio.Stop(ark.StageAudioStream);

        if (ark.PulseAudioStream != null)
            ark.PulseAudioStream = _audio.Stop(ark.PulseAudioStream);
    }

    private void OnArkShutdown(Entity<ArkOfClockworkJusticarComponent> ent, ref ComponentShutdown args)
    {
        StopArkSounds(ent.Comp);
    }

    #endregion

    #region Взаимодействие с Сердцем Ратвара (Зачарования, циферблат рядом и осмотр)

    private void OnHeartInteractHand(Entity<HeartOfRatvarComponent> ent, ref InteractHandEvent args)
    {
        if (args.Handled)
            return;

        // Если печать циферблата активна и рядом (<= DialInstallRange) стоит циферблат — устанавливаем его.
        if (ent.Comp.CurseDial && TryFindNearbyDial(ent, out var dial))
        {
            if (TryStartInstallPart(ent, dial, args.User))
            {
                args.Handled = true;
                return;
            }
        }

        if (TryOpenHeartEnchantMenu(ent, args.User))
            args.Handled = true;
    }

    private void AddHeartVerbs(Entity<HeartOfRatvarComponent> ent, ref GetVerbsEvent<ActivationVerb> args)
    {
        if (!args.CanAccess || !args.CanInteract)
            return;

        var user = args.User;
        if (!_cultistQuery.HasComponent(user))
            return;

        if (ent.Comp.CurseDial && TryFindNearbyDial(ent, out var dial))
        {
            var dialEnt = dial;
            args.Verbs.Add(new ActivationVerb
            {
                Text = Loc.GetString("clockwork-heart-verb-install-dial"),
                Act = () => TryStartInstallPart(ent, dialEnt, user),
                Impact = LogImpact.Medium,
            });
        }

        if (!ent.Comp.CurseDial)
        {
            args.Verbs.Add(new ActivationVerb
            {
                Text = Loc.GetString("clockwork-heart-verb-enchant"),
                Act = () => TryOpenHeartEnchantMenu(ent, user),
                Impact = LogImpact.Low,
            });
        }
    }

    private bool TryFindNearbyDial(Entity<HeartOfRatvarComponent> heart, out Entity<ClockworkPartComponent> dial)
    {
        dial = default;
        if (!_xformQuery.TryGetComponent(heart.Owner, out var heartXform))
            return false;

        var partQuery = EntityQueryEnumerator<ClockworkPartComponent, TransformComponent>();
        while (partQuery.MoveNext(out var uid, out var part, out var xform))
        {
            if (part.PartType != ClockworkPartType.Dial)
                continue;

            if (_transform.InRange(xform.Coordinates, heartXform.Coordinates, heart.Comp.DialInstallRange))
            {
                dial = (uid, part);
                return true;
            }
        }

        return false;
    }

    public bool TryOpenHeartEnchantMenu(Entity<HeartOfRatvarComponent> ent, EntityUid user)
    {
        if (!CanOpenHeartEnchantMenu(ent, user))
            return false;

        DoOpenHeartEnchantMenu(ent, user);
        return true;
    }

    public bool CanOpenHeartEnchantMenu(Entity<HeartOfRatvarComponent> ent, EntityUid user, bool quiet = false)
    {
        if (!_cultistQuery.HasComponent(user))
            return false;

        if (!TryComp<ActorComponent>(user, out _))
            return false;

        if (!_enchantableQuery.HasComponent(ent.Owner))
            return false;

        if (ent.Comp.CurseDial)
        {
            if (!quiet)
                _popup.PopupEntity(Loc.GetString("clockwork-heart-dial-required"), ent.Owner, user, PopupType.MediumCaution);
            return false;
        }

        if (ent.Comp.Overheated)
        {
            if (!quiet)
                _popup.PopupEntity(Loc.GetString("clockwork-heart-overheated"), ent.Owner, user, PopupType.MediumCaution);
            return false;
        }

        return true;
    }

    private void DoOpenHeartEnchantMenu(Entity<HeartOfRatvarComponent> ent, EntityUid user)
    {
        if (!_enchantableQuery.TryGetComponent(ent.Owner, out var enchantable))
            return;

        _itemEnchant.OpenEnchantSelectionMenu(ent.Owner, (ent.Owner, enchantable), user);
    }

    private void OnHeartExamined(Entity<HeartOfRatvarComponent> ent, ref ExaminedEvent args)
    {
        var isCultist = _cultistQuery.HasComponent(args.Examiner);

        if (ent.Comp.TotalCurses > 0)
        {
            if (ent.Comp.CurseDial)
                args.PushMarkup(Loc.GetString(isCultist ? "clockwork-heart-examine-dial-cult" : "clockwork-heart-examine-dial-crew"));
            if (ent.Comp.CurseUpper)
                args.PushMarkup(Loc.GetString(isCultist ? "clockwork-heart-examine-upper-cult" : "clockwork-heart-examine-upper-crew"));
            if (ent.Comp.CurseLower)
                args.PushMarkup(Loc.GetString(isCultist ? "clockwork-heart-examine-lower-cult" : "clockwork-heart-examine-lower-crew"));
        }
        else if (isCultist && !ent.Comp.Summoning)
        {
            args.PushMarkup(Loc.GetString("clockwork-heart-examine-ready", ("cost", ent.Comp.SummonArkPowerCost)));
        }

        if (isCultist && ent.Comp.Overheated)
            args.PushMarkup(Loc.GetString("clockwork-heart-examine-overheated"));
    }

    #endregion

    #region Разрушение Сердца и Ковчега

    private void OnHeartDestruction(Entity<HeartOfRatvarComponent> ent, ref DestructionEventArgs args)
    {
        StopHeartSounds(ent.Comp);
        _audio.PlayPvs(ent.Comp.DestroySound, ent.Owner, AudioParams.Default.WithMaxDistance(7f));

        // Удаляем все оставшиеся небесные детали (без ложного засчитывания установки).
        var partsQuery = EntityQueryEnumerator<ClockworkPartComponent>();
        while (partsQuery.MoveNext(out var partUid, out _))
        {
            QueueDel(partUid);
        }

        var rule = _ruleSystem.GetRule();
        if (rule != null && rule.Stage != ClockworkCultStage.HasRisen)
        {
            rule.ActiveHeart = null;
            rule.RemainingSeals = 3;
            rule.Stage = ClockworkCultStage.NeedHeart;

            _ruleSystem.NotifyCultists(Loc.GetString("clockwork-heart-destroyed-rollback"));
            _chat.DispatchGlobalAnnouncement(
                Loc.GetString("clockwork-heart-destroyed-announcement"),
                sender: Loc.GetString("clockwork-centcomm-paranormal-announcer"),
                playDefault: true,
                colorOverride: Color.Gold);
        }

        UpdateAllPinpointers();
    }

    private void OnArkDestruction(Entity<ArkOfClockworkJusticarComponent> ent, ref DestructionEventArgs args)
    {
        if (ent.Comp.SummonComplete)
            return;

        StopArkSounds(ent.Comp);
        var xform = Transform(ent);
        _audio.PlayGlobal(DisruptedSound, Filter.Broadcast(), false);

        _explosion.QueueExplosion(
            _transform.ToMapCoordinates(xform.Coordinates),
            ExplosionSystem.DefaultExplosionPrototypeId,
            totalIntensity: 200,
            slope: 3,
            maxTileIntensity: 10,
            cause: ent);

        var disruptedMsg = Loc.GetString("clockwork-ark-disrupted-announcement");
        _chat.DispatchGlobalAnnouncement(
            disruptedMsg,
            sender: Loc.GetString("clockwork-centcomm-paranormal-announcer"),
            playDefault: false,
            playTts: false,
            colorOverride: Color.Red);
        _announcementSpeaker.DispatchAnnouncementToAllStations(disruptedMsg, announcementSound: null);

        var rule = _ruleSystem.GetRule();
        if (rule != null)
        {
            rule.Stage = ClockworkCultStage.HasFallen;
        }

        var cultists = EntityQueryEnumerator<ClockworkCultistComponent>();
        while (cultists.MoveNext(out var cultistUid, out _))
        {
            _stun.TryAddParalyzeDuration(cultistUid, TimeSpan.FromSeconds(5));
        }
    }

    #endregion

    #region Заводной указатель (Dial -> Upper -> Lower)

    private void OnPinpointerActivate(Entity<ClockworkPinpointerComponent> ent, ref ActivateInWorldEvent args)
    {
        if (args.Handled || !args.Complex)
            return;

        // Всегда перехватываем активацию (даже для не-культистов), чтобы клик не проваливался в ванильный PinpointerSystem.
        args.Handled = true;
        TryCyclePinpointerMode(ent, args.User);
    }

    public bool TryCyclePinpointerMode(Entity<ClockworkPinpointerComponent> ent, EntityUid user)
    {
        if (!CanCyclePinpointerMode(ent, user))
            return false;

        DoCyclePinpointerMode(ent, user);
        return true;
    }

    public bool CanCyclePinpointerMode(Entity<ClockworkPinpointerComponent> ent, EntityUid user, bool quiet = false)
    {
        if (!_cultistQuery.HasComponent(user))
            return false;

        return _pinpointerQuery.HasComponent(ent.Owner);
    }

    private void DoCyclePinpointerMode(Entity<ClockworkPinpointerComponent> ent, EntityUid user)
    {
        if (!_pinpointerQuery.TryGetComponent(ent.Owner, out var pinpointer))
            return;

        // Первое нажатие начинает с Dial (индекс 0), последующие циклически переключают Dial -> Upper -> Lower.
        var startIndex = ent.Comp.ModeInitialized
            ? (Array.IndexOf(PinpointerModes, ent.Comp.TargetMode) + 1) % PinpointerModes.Length
            : 0;

        for (var i = 0; i < PinpointerModes.Length; i++)
        {
            var candidateMode = PinpointerModes[(startIndex + i) % PinpointerModes.Length];
            var target = FindPartByType(ent.Owner, candidateMode);
            if (target == null)
                continue;

            ent.Comp.TargetMode = candidateMode;
            ent.Comp.ModeInitialized = true;
            Dirty(ent.Owner, ent.Comp);

            _pinpointer.SetActive((ent.Owner, pinpointer), true);
            if (pinpointer.Target == target)
                _pinpointer.SetTarget((ent.Owner, pinpointer), null);
            _pinpointer.SetTarget((ent.Owner, pinpointer), target);
            SyncPinpointerAppearance(ent.Owner, pinpointer);
            _popup.PopupEntity(Loc.GetString(GetPinpointerModeLocKey(candidateMode)), ent.Owner, user);
            return;
        }

        ent.Comp.ModeInitialized = false;
        Dirty(ent.Owner, ent.Comp);
        _pinpointer.SetTarget((ent.Owner, pinpointer), null);
        _pinpointer.SetActive((ent.Owner, pinpointer), false);
        SyncPinpointerAppearance(ent.Owner, pinpointer);
        _popup.PopupEntity(Loc.GetString("clockwork-pinpointer-no-targets"), ent.Owner, user);
    }

    public EntityUid? FindPartByType(EntityUid sourceUid, ClockworkPartType partType)
    {
        if (!_xformQuery.TryGetComponent(sourceUid, out var sourceXform))
            return null;

        var mapId = sourceXform.MapID;
        var sourceWorldPos = _transform.GetWorldPosition(sourceXform);

        EntityUid? nearest = null;
        var nearestDistSq = float.MaxValue;

        var query = EntityQueryEnumerator<ClockworkPartComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var part, out var xform))
        {
            if (part.PartType != partType ||
                xform.MapID != mapId ||
                TerminatingOrDeleted(uid) ||
                EntityManager.IsQueuedForDeletion(uid))
            {
                continue;
            }

            var distSq = (_transform.GetWorldPosition(xform) - sourceWorldPos).LengthSquared();
            if (distSq < nearestDistSq)
            {
                nearestDistSq = distSq;
                nearest = uid;
            }
        }

        return nearest;
    }

    private void UpdateAllPinpointers()
    {
        var pinpointerQuery = EntityQueryEnumerator<ClockworkPinpointerComponent, PinpointerComponent>();
        while (pinpointerQuery.MoveNext(out var uid, out var clockPin, out var pinpointer))
        {
            if (!pinpointer.IsActive)
                continue;

            var target = FindPartByType(uid, clockPin.TargetMode);
            if (target == null)
            {
                // Если текущая деталь установлена/удалена — переключаемся на следующую доступную.
                foreach (var mode in PinpointerModes)
                {
                    target = FindPartByType(uid, mode);
                    if (target != null)
                    {
                        clockPin.TargetMode = mode;
                        Dirty(uid, clockPin);
                        break;
                    }
                }
            }

            if (target == null)
            {
                clockPin.ModeInitialized = false;
                Dirty(uid, clockPin);
                _pinpointer.SetActive((uid, pinpointer), false);
            }

            _pinpointer.SetTarget((uid, pinpointer), target);
            SyncPinpointerAppearance(uid, pinpointer);
        }
    }

    private void SyncPinpointerAppearance(EntityUid uid, PinpointerComponent pinpointer)
    {
        _appearance.SetData(uid, PinpointerVisuals.IsActive, pinpointer.IsActive);
        _appearance.SetData(uid, PinpointerVisuals.TargetDistance, pinpointer.DistanceToTarget);
    }

    private static LocId GetPinpointerModeLocKey(ClockworkPartType mode)
    {
        return mode switch
        {
            ClockworkPartType.Dial => "clockwork-pinpointer-mode-dial",
            ClockworkPartType.Upper => "clockwork-pinpointer-mode-upper",
            ClockworkPartType.Lower => "clockwork-pinpointer-mode-lower",
            _ => "clockwork-pinpointer-mode-dial",
        };
    }

    #endregion
}
