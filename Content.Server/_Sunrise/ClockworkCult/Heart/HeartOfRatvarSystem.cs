using System.Linq;
using System.Numerics;
using Content.Server._Sunrise.ClockworkCult.GameRule;
using Content.Server._Sunrise.WorldConversion;
using Content.Server.Chat.Systems;
using Content.Server.Destructible;
using Content.Server.Explosion.EntitySystems;
using Content.Server.Pinpointer;
using Content.Server.RoundEnd;
using Content.Shared._Sunrise.ClockworkCult;
using Content.Shared._Sunrise.ClockworkCult.Components;
using Content.Shared._Sunrise.Disguise;
using Content.Shared._Sunrise.ItemEnchant;
using Content.Shared._Sunrise.WorldConversion;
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
using Content.Shared.Emp;
using Content.Shared.Interaction;
using Content.Shared.Light.EntitySystems;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Pinpointer;
using Content.Shared.Popups;
using Content.Shared.Speech.Muting;
using Content.Shared.StatusEffect;
using Content.Shared.Stunnable;
using Content.Shared.Verbs;
using Content.Shared.Warps;
using Robust.Server.GameObjects;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Map;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Server._Sunrise.ClockworkCult.Heart;

/// <summary>
/// Server system managing the Heart of Ratvar lifecycle, defense abilities, power generation, and summoning ritual.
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

    [Dependency] private EntityQuery<TransformComponent> _xformQuery = default!;
    [Dependency] private EntityQuery<ClockworkCultistComponent> _cultistQuery = default!;
    [Dependency] private EntityQuery<MobStateComponent> _mobStateQuery = default!;
    [Dependency] private EntityQuery<BloodstreamComponent> _bloodstreamQuery = default!;
    [Dependency] private EntityQuery<BibleUserComponent> _bibleUserQuery = default!;
    [Dependency] private EntityQuery<ActiveItemEnchantComponent> _activeEnchantQuery = default!;
    [Dependency] private EntityQuery<EnchantableItemComponent> _enchantableQuery = default!;
    [Dependency] private EntityQuery<PinpointerComponent> _pinpointerQuery = default!;
    [Dependency] private EntityQuery<ClockworkPartComponent> _partQuery = default!;

    private static readonly EntProtoId RatvarMobPrototype = "MobRatvarSpawn";
    private static readonly EntProtoId ArkPrototype = "SunriseArkOfClockworkJusticar";
    private static readonly EntProtoId HeartPrototypeId = "SunriseHeartOfRatvar";
    private static readonly EntProtoId SlabPrototypeId = "SunriseClockworkSlab";
    private static readonly EntProtoId ReconstructEffectId = "SunriseEffectReconstruct";
    private static readonly ProtoId<ReagentPrototype> EpinephrineReagent = "Epinephrine";

    private static readonly SoundSpecifier BellSound = new SoundPathSpecifier("/Audio/_Sunrise/ClockworkCult/invoke_general.ogg");
    private static readonly SoundSpecifier DisruptedSound = new SoundPathSpecifier("/Audio/_Sunrise/ClockworkCult/clockcult_gateway_disrupted.ogg");
    private static readonly SoundSpecifier RatvarRisesSound = new SoundPathSpecifier("/Audio/_Sunrise/ClockworkCult/ratvar_rises.ogg");
    private static readonly SoundSpecifier HeartBeatSound = new SoundPathSpecifier("/Audio/_Sunrise/ClockworkCult/heart_beat.ogg");
    private static readonly SoundSpecifier ReconstructSound = new SoundPathSpecifier("/Audio/_Sunrise/ClockworkCult/reconstruct.ogg");
    private static readonly SoundSpecifier GearTickingSound = new SoundPathSpecifier("/Audio/_Sunrise/ClockworkCult/heart_tick_tock.ogg");

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<ClockworkAltarComponent, InteractUsingEvent>(OnAltarInteractUsing);
        SubscribeLocalEvent<ClockworkAltarComponent, InteractHandEvent>(OnAltarInteractHand);
        SubscribeLocalEvent<ClockworkAltarComponent, SummonHeartOnAltarDoAfterEvent>(OnAltarSummonHeartDoAfter);

        SubscribeLocalEvent<ClockworkPartComponent, InteractUsingEvent>(OnSealInteractUsing);
        SubscribeLocalEvent<ClockworkPartComponent, BreakSealDoAfterEvent>(OnSealBreakDoAfter);
        SubscribeLocalEvent<ClockworkPartComponent, DestructionEventArgs>(OnSealDestruction);

        SubscribeLocalEvent<HeartOfRatvarComponent, InteractHandEvent>(OnHeartInteractHand);
        SubscribeLocalEvent<HeartOfRatvarComponent, GetVerbsEvent<ActivationVerb>>(AddHeartVerbs);
        SubscribeLocalEvent<HeartOfRatvarComponent, DestructionEventArgs>(OnHeartDestruction);

        SubscribeLocalEvent<ArkOfClockworkJusticarComponent, DestructionEventArgs>(OnArkDestruction);

        SubscribeLocalEvent<ClockworkPinpointerComponent, ActivateInWorldEvent>(OnPinpointerActivate);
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

        var heartQuery = EntityQueryEnumerator<HeartOfRatvarComponent, TransformComponent>();
        while (heartQuery.MoveNext(out var uid, out var heart, out var xform))
        {
            if (curTime < heart.NextPulse)
                continue;

            heart.NextPulse = curTime + heart.PulseInterval;
            heart.PulseCount++;

            if (heart.CaptureRange < 12f && heart.PulseCount % 3 == 0)
            {
                heart.CaptureRange = Math.Min(12f, heart.CaptureRange + 1f);
            }
            Dirty(uid, heart);

            _audio.PlayPvs(HeartBeatSound, uid);

            _worldConversion.ConvertArea(xform.Coordinates, heart.CaptureRange, heart.ConversionMap);

            if (_activeEnchantQuery.TryGetComponent(uid, out var activeEnchant))
            {
                if (activeEnchant.EnchantId == "ClockworkEnchantHeartEmp")
                {
                    var mapCoords = _transform.ToMapCoordinates(xform.Coordinates);
                    foreach (var entity in _lookup.GetEntitiesInRange(mapCoords, heart.CaptureRange))
                    {
                        if (_cultistQuery.HasComponent(entity))
                            continue;

                        _emp.TryEmpEffects(entity, 50000f, TimeSpan.FromSeconds(15), uid);
                    }
                    Spawn(SharedEmpSystem.EmpPulseEffectPrototype, mapCoords);
                    _audio.PlayPvs(SharedEmpSystem.EmpSound, uid);
                    _itemEnchant.TryDisenchant((uid, activeEnchant));
                }
                else if (activeEnchant.EnchantId == "ClockworkEnchantHeartHeal")
                {
                    var healDamage = new DamageSpecifier();
                    healDamage.DamageDict["Blunt"] = -30;
                    healDamage.DamageDict["Slash"] = -25;
                    healDamage.DamageDict["Piercing"] = -25;
                    healDamage.DamageDict["Heat"] = -40;
                    healDamage.DamageDict["Shock"] = -20;
                    healDamage.DamageDict["Cold"] = -20;

                    var cultists = EntityQueryEnumerator<ClockworkCultistComponent, TransformComponent>();
                    while (cultists.MoveNext(out var cultistUid, out _, out var cultistXform))
                    {
                        if (_mobStateQuery.TryGetComponent(cultistUid, out var mobState) && !_mobState.IsAlive(cultistUid, mobState))
                            continue;

                        if (cultistXform.Coordinates.InRange(EntityManager, xform.Coordinates, heart.CaptureRange))
                        {
                            _damageable.TryChangeDamage(cultistUid, healDamage, true);

                            if (_bloodstreamQuery.TryGetComponent(cultistUid, out var bloodstream))
                            {
                                _bloodstream.TryModifyBleedAmount((cultistUid, bloodstream), -bloodstream.BleedAmount);
                                var solution = new Solution();
                                solution.AddReagent(EpinephrineReagent, 5);
                                _bloodstream.TryAddToBloodstream(cultistUid, solution);
                            }
                        }
                    }
                    _itemEnchant.TryDisenchant((uid, activeEnchant));
                }
                else if (activeEnchant.EnchantId == "ClockworkEnchantHeartStun")
                {
                    var mapCoords = _transform.ToMapCoordinates(xform.Coordinates);
                    foreach (var entity in _lookup.GetEntitiesInRange(mapCoords, heart.CaptureRange))
                    {
                        if (_cultistQuery.HasComponent(entity) || _bibleUserQuery.HasComponent(entity))
                            continue;

                        if (!_mobStateQuery.TryGetComponent(entity, out var mobState) || !_mobState.IsAlive(entity, mobState))
                            continue;

                        _stun.TryAddParalyzeDuration(entity, TimeSpan.FromSeconds(6));
                        _statusEffects.TryAddStatusEffect<MutedStatusEffectComponent>(entity, "StatusEffectMuted", TimeSpan.FromSeconds(10), true);
                    }
                    _itemEnchant.TryDisenchant((uid, activeEnchant));
                }
            }
            else
            {
                var healDamage = new DamageSpecifier();
                healDamage.DamageDict["Blunt"] = -10;
                healDamage.DamageDict["Slash"] = -10;
                healDamage.DamageDict["Piercing"] = -10;
                healDamage.DamageDict["Heat"] = -15;
                healDamage.DamageDict["Shock"] = -15;

                var cultists = EntityQueryEnumerator<ClockworkCultistComponent, TransformComponent>();
                while (cultists.MoveNext(out var cultistUid, out _, out var cultistXform))
                {
                    if (_mobStateQuery.TryGetComponent(cultistUid, out var mobState) && !_mobState.IsAlive(cultistUid, mobState))
                        continue;

                    if (cultistXform.Coordinates.InRange(EntityManager, xform.Coordinates, heart.CaptureRange))
                    {
                        _damageable.TryChangeDamage(cultistUid, healDamage, true);
                    }
                }
            }
        }

        var arkQuery = EntityQueryEnumerator<ArkOfClockworkJusticarComponent, TransformComponent>();
        while (arkQuery.MoveNext(out var arkUid, out var ark, out var arkXform))
        {
            if (ark.SummonComplete)
                continue;

            if (curTime >= ark.NextPulse)
            {
                ark.NextPulse = curTime + ark.PulseInterval;

                var healDamage = new DamageSpecifier();
                healDamage.DamageDict["Blunt"] = -10;
                healDamage.DamageDict["Slash"] = -10;
                healDamage.DamageDict["Piercing"] = -10;
                healDamage.DamageDict["Heat"] = -15;
                healDamage.DamageDict["Shock"] = -15;

                var cultists = EntityQueryEnumerator<ClockworkCultistComponent, TransformComponent>();
                while (cultists.MoveNext(out var cultistUid, out _, out var cultistXform))
                {
                    if (_mobStateQuery.TryGetComponent(cultistUid, out var mobState) && !_mobState.IsAlive(cultistUid, mobState))
                        continue;

                    if (cultistXform.Coordinates.InRange(EntityManager, arkXform.Coordinates, ark.PulseRange))
                    {
                        _damageable.TryChangeDamage(cultistUid, healDamage, true);
                    }
                }

                _worldConversion.ConvertArea(arkXform.Coordinates, ark.PulseRange, "ClockworkWorldConversion");
                _audio.PlayPvs(HeartBeatSound, arkUid);
            }

            var remaining = ark.CountdownEnd - curTime;
            var totalSeconds = ark.CountdownDuration.TotalSeconds;
            var elapsedSeconds = totalSeconds - remaining.TotalSeconds;

            if (remaining <= TimeSpan.Zero)
            {
                ark.SummonComplete = true;
                Dirty(arkUid, ark);

                _audio.PlayGlobal(RatvarRisesSound, Filter.Broadcast(), false);
                _chat.DispatchGlobalAnnouncement(
                    Loc.GetString("clockwork-ratvar-has-risen-announcement"),
                    sender: Loc.GetString("clockwork-centcomm-paranormal-announcer"),
                    playDefault: false,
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

                _chat.DispatchGlobalAnnouncement(
                    Loc.GetString("clockwork-ark-stage-2-announcement"),
                    sender: Loc.GetString("clockwork-centcomm-paranormal-announcer"),
                    playDefault: true,
                    colorOverride: Color.Orange);

                _audio.PlayGlobal(new SoundPathSpecifier("/Audio/_Sunrise/ClockworkCult/clockcult_gateway_active.ogg"), Filter.Broadcast(), false);

                _pointLight.SetRadius(arkUid, 10f);
                _pointLight.SetEnergy(arkUid, 4.5f);
            }
            else if (elapsedSeconds >= 120 && ark.ActivationStage < 3)
            {
                ark.ActivationStage = 3;
                Dirty(arkUid, ark);

                _chat.DispatchGlobalAnnouncement(
                    Loc.GetString("clockwork-ark-stage-3-announcement"),
                    sender: Loc.GetString("clockwork-centcomm-paranormal-announcer"),
                    playDefault: true,
                    colorOverride: Color.Red);

                _audio.PlayGlobal(new SoundPathSpecifier("/Audio/_Sunrise/ClockworkCult/clockcult_gateway_closing.ogg"), Filter.Broadcast(), false);

                _pointLight.SetRadius(arkUid, 14f);
                _pointLight.SetEnergy(arkUid, 6.0f);
            }
        }
    }

    #region Призыв Сердца Ратвара на Алтаре Верующих

    private void OnAltarInteractUsing(Entity<ClockworkAltarComponent> altar, ref InteractUsingEvent args)
    {
        if (args.Handled)
            return;

        if (!_xformQuery.TryGetComponent(altar.Owner, out var altarXform) || !altarXform.Anchored)
            return;

        if (_activeEnchantQuery.HasComponent(args.Used))
            return;

        if (TryStartSummonHeartOnAltar(altar, args.User))
            args.Handled = true;
    }

    private void OnAltarInteractHand(Entity<ClockworkAltarComponent> altar, ref InteractHandEvent args)
    {
        if (args.Handled)
            return;

        var rule = _ruleSystem.GetRule();
        if (rule != null && rule.Stage == ClockworkCultStage.NeedHeart)
        {
            if (TryStartSummonHeartOnAltar(altar, args.User))
                args.Handled = true;
        }
    }

    public bool TryStartSummonHeartOnAltar(Entity<ClockworkAltarComponent> altar, EntityUid user)
    {
        if (!CanStartSummonHeartOnAltar(altar, user))
            return false;

        DoStartSummonHeartOnAltar(altar, user);
        return true;
    }

    public bool CanStartSummonHeartOnAltar(Entity<ClockworkAltarComponent> altar, EntityUid user, bool quiet = false)
    {
        if (!_cultistQuery.HasComponent(user))
            return false;

        var rule = _ruleSystem.GetRule();
        if (rule == null || rule.Stage != ClockworkCultStage.NeedHeart)
            return false;

        if (!_xformQuery.TryGetComponent(altar.Owner, out var altarXform))
            return false;

        if (!altarXform.Anchored)
        {
            if (!quiet)
                _popup.PopupEntity(Loc.GetString("clockwork-altar-not-anchored"), altar.Owner, user, PopupType.MediumCaution);
            return false;
        }

        if (_disguise.IsDisguised(altar.Owner))
            return false;

        var inZone = rule.RitualZones.Count == 0 ||
                     rule.RitualZones.Any(z => z.Coords.InRange(EntityManager, altarXform.Coordinates, 10f));

        if (!inZone)
        {
            if (!quiet)
            {
                var zones = string.Join(", ", rule.RitualZones.Select(z => z.Name));
                _popup.PopupEntity(Loc.GetString("clockwork-altar-not-in-zone", ("zones", zones)), altar.Owner, user, PopupType.MediumCaution);
            }
            return false;
        }

        return true;
    }

    private void DoStartSummonHeartOnAltar(Entity<ClockworkAltarComponent> altar, EntityUid user)
    {
        var altarCoords = Transform(altar.Owner).Coordinates;

        Spawn(ReconstructEffectId, altarCoords);
        _audio.PlayPvs(ReconstructSound, altar.Owner);

        _popup.PopupEntity(Loc.GetString("clockwork-altar-summon-heart-doafter"), altar.Owner, user);

        var doAfterArgs = new DoAfterArgs(EntityManager, user, TimeSpan.FromSeconds(5), new SummonHeartOnAltarDoAfterEvent(), altar.Owner, target: altar.Owner)
        {
            BreakOnMove = true,
            BreakOnDamage = true,
            NeedHand = true,
        };

        _doAfter.TryStartDoAfter(doAfterArgs);
    }

    private void OnAltarSummonHeartDoAfter(Entity<ClockworkAltarComponent> altar, ref SummonHeartOnAltarDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled)
            return;

        args.Handled = true;
        DoSummonHeart(altar, args.User);
    }

    private void DoSummonHeart(Entity<ClockworkAltarComponent> altar, EntityUid user)
    {
        var rule = _ruleSystem.GetRule();
        if (rule == null || rule.Stage != ClockworkCultStage.NeedHeart)
            return;

        var coords = Transform(altar.Owner).Coordinates;

        QueueDel(altar.Owner);
        var heart = Spawn(HeartPrototypeId, coords);
        rule.ActiveHeart = heart;
        rule.Stage = ClockworkCultStage.BreakSeals;

        SpawnCelestialSeals(coords);

        Spawn("SunriseClockworkPinpointer", coords.Offset(new Vector2(1, 0)));
        Spawn("SunriseClockworkPinpointer", coords.Offset(new Vector2(-1, 0)));
        Spawn("SunriseClockworkPinpointer", coords.Offset(new Vector2(0, 1)));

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

    private void SpawnCelestialSeals(EntityCoordinates heartCoords)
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

        Spawn("SunriseClockworkSealDial", pos1);
        Spawn("SunriseClockworkSealUpper", pos2);
        Spawn("SunriseClockworkSealLower", pos3);
    }

    #endregion

    #region Взлом 3 Небесных Печатей

    private void OnSealInteractUsing(Entity<ClockworkPartComponent> seal, ref InteractUsingEvent args)
    {
        if (args.Handled)
            return;

        if (TryBreakSealWithSlab(seal, args.Used, args.User))
            args.Handled = true;
    }

    public bool TryBreakSealWithSlab(Entity<ClockworkPartComponent> seal, EntityUid used, EntityUid user)
    {
        if (!CanBreakSealWithSlab(seal, used, user))
            return false;

        DoStartBreakSealWithSlab(seal, used, user);
        return true;
    }

    public bool CanBreakSealWithSlab(Entity<ClockworkPartComponent> seal, EntityUid used, EntityUid user, bool quiet = false)
    {
        if (!_cultistQuery.HasComponent(user))
            return false;

        var isSlab = HasComp<ClockworkSlabComponent>(used) ||
                     (Prototype(used) is { } proto && proto.ID == SlabPrototypeId.Id);
        if (!isSlab)
            return false;

        return true;
    }

    private void DoStartBreakSealWithSlab(Entity<ClockworkPartComponent> seal, EntityUid used, EntityUid user)
    {
        _audio.PlayPvs(GearTickingSound, seal.Owner);
        _popup.PopupEntity(Loc.GetString("clockwork-seal-breaking-doafter"), seal.Owner, user);

        var doAfterArgs = new DoAfterArgs(EntityManager, user, TimeSpan.FromSeconds(8), new BreakSealDoAfterEvent(), seal.Owner, target: seal.Owner, used: used)
        {
            BreakOnMove = true,
            BreakOnDamage = true,
            NeedHand = true,
        };

        _doAfter.TryStartDoAfter(doAfterArgs);
    }

    private void OnSealBreakDoAfter(Entity<ClockworkPartComponent> seal, ref BreakSealDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled)
            return;

        args.Handled = true;
        _popup.PopupEntity(Loc.GetString("clockwork-seal-slab-broken"), seal.Owner, args.User);
        DoBreakSeal(seal, args.User);
    }

    private void OnSealDestruction(Entity<ClockworkPartComponent> seal, ref DestructionEventArgs args)
    {
        DoBreakSeal(seal, null);
    }

    private void DoBreakSeal(Entity<ClockworkPartComponent> seal, EntityUid? user)
    {
        var sealXform = Transform(seal.Owner);
        var coords = sealXform.Coordinates;

        _worldConversion.ConvertArea(coords, 3f, "ClockworkWorldConversion");
        _audio.PlayPvs(ReconstructSound, seal.Owner);

        var heartQuery = EntityQueryEnumerator<HeartOfRatvarComponent, TransformComponent>();
        EntityUid? heartUid = null;
        HeartOfRatvarComponent? heartComp = null;
        TransformComponent? heartXform = null;

        if (heartQuery.MoveNext(out var hUid, out var hComp, out var hXform))
        {
            heartUid = hUid;
            heartComp = hComp;
            heartXform = hXform;
        }

        var partType = seal.Comp.PartType;
        QueueDel(seal.Owner);

        if (heartUid != null && heartComp != null && heartXform != null)
        {
            switch (partType)
            {
                case ClockworkPartType.Dial:
                    heartComp.CurseDial = false;
                    break;
                case ClockworkPartType.Upper:
                    heartComp.CurseUpper = false;
                    break;
                case ClockworkPartType.Lower:
                    heartComp.CurseLower = false;
                    break;
            }
            Dirty(heartUid.Value, heartComp);

            var remaining = heartComp.TotalCurses;
            if (remaining > 0)
            {
                _ruleSystem.NotifyCultists(Loc.GetString("clockwork-seals-remaining", ("count", remaining)));
            }
            else
            {
                _ruleSystem.NotifyCultists(Loc.GetString("clockwork-all-seals-broken"));

                TransformHeartToArk((heartUid.Value, heartComp, heartXform));
            }
        }

        UpdateAllPinpointers();
    }

    public void TransformHeartToArk(Entity<HeartOfRatvarComponent, TransformComponent> ent)
    {
        var (heartUid, _, heartXform) = ent;
        var coords = heartXform.Coordinates;
        QueueDel(heartUid);

        var ark = Spawn(ArkPrototype, coords);
        var arkComp = EnsureComp<ArkOfClockworkJusticarComponent>(ark);
        arkComp.CountdownEnd = _timing.CurTime + arkComp.CountdownDuration;
        arkComp.NextPulse = _timing.CurTime + arkComp.PulseInterval;
        arkComp.ActivationStage = 1;
        Dirty(ark, arkComp);

        var rule = _ruleSystem.GetRule();
        if (rule != null)
        {
            rule.Stage = ClockworkCultStage.NeedsSummoning;
        }

        var location = FormattedMessage.RemoveMarkupOrThrow(_navMap.GetNearestBeaconString(_transform.ToMapCoordinates(coords), true));
        if (string.IsNullOrWhiteSpace(location))
            location = Loc.GetString("clockwork-location-unknown");

        _chat.DispatchGlobalAnnouncement(
            Loc.GetString("clockwork-ark-summoning-started-announcement", ("location", location)),
            sender: Loc.GetString("clockwork-centcomm-paranormal-announcer"),
            playDefault: true,
            colorOverride: Color.Orange);

        _audio.PlayGlobal(new SoundPathSpecifier("/Audio/_Sunrise/ClockworkCult/clockcult_gateway_charging.ogg"), Filter.Broadcast(), false);
        _ruleSystem.NotifyCultists(Loc.GetString("clockwork-summoning-ritual-begun"));
    }

    #endregion

    #region Взаимодействие с Сердцем Ратвара (Зачарования)

    private void OnHeartInteractHand(Entity<HeartOfRatvarComponent> ent, ref InteractHandEvent args)
    {
        if (args.Handled)
            return;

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

        args.Verbs.Add(new ActivationVerb
        {
            Text = Loc.GetString("clockwork-heart-verb-enchant"),
            Act = () => TryOpenHeartEnchantMenu(ent, user),
            Impact = LogImpact.Low,
        });
    }

    public bool TryOpenHeartEnchantMenu(Entity<HeartOfRatvarComponent> ent, EntityUid user)
    {
        if (!_cultistQuery.HasComponent(user))
            return false;

        if (!TryComp<ActorComponent>(user, out var actor))
            return false;

        if (!_enchantableQuery.TryGetComponent(ent.Owner, out var enchantable))
            return false;

        if (_activeEnchantQuery.HasComponent(ent.Owner))
        {
            _popup.PopupEntity(Loc.GetString("item-enchant-already-enchanted"), ent.Owner, user);
            return false;
        }

        _itemEnchant.OpenEnchantSelectionMenu(ent.Owner, (ent.Owner, enchantable), user);
        return true;
    }

    #endregion

    #region Разрушение Сердца и Ковчега

    private void OnHeartDestruction(Entity<HeartOfRatvarComponent> ent, ref DestructionEventArgs args)
    {
        _ruleSystem.NotifyCultists(Loc.GetString("clockwork-heart-destroyed"));
        var rule = _ruleSystem.GetRule();
        if (rule != null && rule.Stage != ClockworkCultStage.HasRisen)
        {
            rule.Stage = ClockworkCultStage.HasFallen;

            _chat.DispatchGlobalAnnouncement(
                Loc.GetString("clockwork-heart-destroyed-announcement"),
                sender: Loc.GetString("clockwork-centcomm-paranormal-announcer"),
                playDefault: true,
                colorOverride: Color.Red);

            var cultists = EntityQueryEnumerator<ClockworkCultistComponent>();
            while (cultists.MoveNext(out var cultistUid, out _))
            {
                _stun.TryAddParalyzeDuration(cultistUid, TimeSpan.FromSeconds(5));
            }
        }
    }

    private void OnArkDestruction(Entity<ArkOfClockworkJusticarComponent> ent, ref DestructionEventArgs args)
    {
        if (ent.Comp.SummonComplete)
            return;

        var xform = Transform(ent);
        _audio.PlayPvs(DisruptedSound, ent);

        _explosion.QueueExplosion(
            _transform.ToMapCoordinates(xform.Coordinates),
            ExplosionSystem.DefaultExplosionPrototypeId,
            totalIntensity: 200,
            slope: 3,
            maxTileIntensity: 10,
            cause: ent);

        _chat.DispatchGlobalAnnouncement(
            Loc.GetString("clockwork-ark-disrupted-announcement"),
            sender: Loc.GetString("clockwork-centcomm-paranormal-announcer"),
            playDefault: true,
            colorOverride: Color.Red);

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

    #region Пинпоинтер Небесных Печатей

    private void OnPinpointerActivate(Entity<ClockworkPinpointerComponent> ent, ref ActivateInWorldEvent args)
    {
        if (args.Handled || !args.Complex)
            return;

        var user = args.User;
        if (!_cultistQuery.HasComponent(user))
            return;

        if (!_pinpointerQuery.TryGetComponent(ent.Owner, out var pinpointer))
            return;

        var nearest = FindNearestSeal(ent.Owner);
        if (nearest != null)
        {
            _pinpointer.SetTarget((ent.Owner, pinpointer), nearest);
            _popup.PopupEntity(Loc.GetString("clockwork-pinpointer-target-locked", ("target", Name(nearest.Value))), ent.Owner, user);
        }
        else
        {
            _pinpointer.SetTarget((ent.Owner, pinpointer), null);
            _popup.PopupEntity(Loc.GetString("clockwork-pinpointer-no-targets"), ent.Owner, user);
        }
    }

    public EntityUid? FindNearestSeal(EntityUid sourceUid)
    {
        if (!_xformQuery.TryGetComponent(sourceUid, out var sourceXform))
            return null;

        var mapId = sourceXform.MapID;
        var sourceWorldPos = _transform.GetWorldPosition(sourceXform);

        EntityUid? nearest = null;
        var nearestDistSq = float.MaxValue;

        var query = EntityQueryEnumerator<ClockworkPartComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out _, out var xform))
        {
            if (xform.MapID != mapId)
                continue;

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
        while (pinpointerQuery.MoveNext(out var uid, out _, out var pinpointer))
        {
            if (!pinpointer.IsActive)
                continue;

            var nearest = FindNearestSeal(uid);
            _pinpointer.SetTarget((uid, pinpointer), nearest);
        }
    }

    #endregion
}
