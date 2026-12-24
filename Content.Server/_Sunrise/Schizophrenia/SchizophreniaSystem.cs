using Content.Shared._Sunrise.Schizophrenia;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Movement.Systems;
using Content.Shared.Pointing;
using Robust.Shared.Player;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._Sunrise.Schizophrenia;

/// <summary>
/// Серверная система обработки приступов шизофрении и нанесения урона мозгу.
/// </summary>
public sealed partial class SchizophreniaSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private DamageableSystem _damageable = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private MovementSpeedModifierSystem _movementSpeed = default!;

    private enum HallucinationTier : byte
    {
        Light,
        Medium,
        Heavy
    }

    private static readonly HallucinationType[] LightHallucinations =
    [
        HallucinationType.FakeSpeech,
        HallucinationType.VoiceInHead,
        HallucinationType.RusherPhantom,
        HallucinationType.PhantomAirlockSteps,
        HallucinationType.TeslaApproach,
        HallucinationType.SpaceTeleport
    ];

    private static readonly HallucinationType[] MediumHallucinations =
    [
        HallucinationType.CritterAttack,
        HallucinationType.EnemyAppear,
        HallucinationType.EyeInterface,
        HallucinationType.SpeechReplace,
        HallucinationType.BrainTickle
    ];

    private static readonly HallucinationType[] HeavyHallucinations =
    [
        HallucinationType.BloodyCorpses,
        HallucinationType.FakeSuicide
    ];

    private static readonly HashSet<HallucinationType> OneTimePerRoundEvents =
    [
        HallucinationType.SpaceTeleport,
        HallucinationType.BloodyCorpses,
        HallucinationType.FakeSuicide
    ];

    public override void Initialize()
    {
        base.Initialize();

        SubscribeNetworkEvent<SchizophreniaAdminTriggerEvent>(OnAdminTriggerEvent);
        SubscribeNetworkEvent<SchizophreniaAdminToggleEvent>(OnAdminToggleEvent);
        SubscribeLocalEvent<PlayerAttachedEvent>(OnPlayerAttached);
        SubscribeLocalEvent<PlayerDetachedEvent>(OnPlayerDetached);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        UpdateHallucinations();

        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<SchizophreniaComponent, ActorComponent>();
        while (query.MoveNext(out var uid, out var comp, out var actor))
        {
            ProcessTierTimers((uid, comp), actor.PlayerSession, now);
        }
    }

    [SubscribeLocalEvent]
    private void OnStartup(Entity<SchizophreniaComponent> ent, ref ComponentStartup args)
    {
        var now = _timing.CurTime;
        ent.Comp.NextLightEpisodeTime = now + TimeSpan.FromSeconds(ent.Comp.InitialGracePeriod);
        ent.Comp.NextMediumEpisodeTime = now + TimeSpan.FromSeconds(ent.Comp.MediumEpisodeInterval);
        ent.Comp.NextHeavyEpisodeTime = now + TimeSpan.FromSeconds(ent.Comp.HeavyEpisodeInterval);
    }

    [SubscribeLocalEvent]
    private void OnShutdown(Entity<SchizophreniaComponent> ent, ref ComponentShutdown args)
    {
        CleanupAllHallucinationsForViewer(ent.Owner);

        if (TryComp<ActorComponent>(ent.Owner, out var actor))
            RaiseNetworkEvent(new SchizophreniaClearEffectsEvent(), actor.PlayerSession);
    }

    [SubscribeLocalEvent]
    private void OnDamageModify(Entity<DamageableComponent> ent, ref DamageModifyEvent args)
    {
        if (args.Origin == null)
            return;

        var origin = args.Origin.Value;
        if (HasComp<HallucinationEntityComponent>(origin) ||
            HasComp<HallucinationEntityComponent>(Transform(origin).ParentUid))
        {
            args.Damage = new();
        }
    }

    [SubscribeLocalEvent]
    private void OnHallucinationPointed(Entity<HallucinationEntityComponent> ent, ref PointingAttemptEvent args)
    {
        if (ent.Comp.DespawnOnHit)
            CleanupHallucination(ent.Owner);
    }

    [SubscribeLocalEvent]
    private void OnMobStateChanged(Entity<SchizophreniaComponent> ent, ref MobStateChangedEvent args)
    {
        if (args.NewMobState != MobState.Dead)
            return;

        RemComp<SchizophreniaComponent>(ent.Owner);
    }

    private void OnPlayerDetached(PlayerDetachedEvent args)
    {
        CleanupAllHallucinationsForViewer(args.Entity);
        RaiseNetworkEvent(new SchizophreniaClearEffectsEvent(), args.Player);
    }

    private void OnPlayerAttached(PlayerAttachedEvent args)
    {
        if (!TryComp<SchizophreniaComponent>(args.Entity, out var comp))
            return;

        if (comp.PersonalVisibilityLayer != 0 && TryComp<EyeComponent>(args.Entity, out var eye))
            _eye.SetVisibilityMask(args.Entity, eye.VisibilityMask | comp.PersonalVisibilityLayer, eye);
    }

    /// <summary>
    /// Пытается вызвать случайный приступ галлюцинаций у указанной сущности.
    /// </summary>
    /// <returns>True, если приступ успешно запущен.</returns>
    public bool TryTriggerEpisode(Entity<SchizophreniaComponent> ent, ICommonSession session)
    {
        if (!CanTriggerEpisode(ent))
            return false;

        return TryTriggerTierEpisode(ent, session, HallucinationTier.Light, ignoreChance: true);
    }

    /// <summary>
    /// Проверяет, может ли сущность испытать приступ в текущем состоянии.
    /// </summary>
    /// <returns>True, если персонаж дееспособен.</returns>
    public bool CanTriggerEpisode(Entity<SchizophreniaComponent> ent)
    {
        return !_mobState.IsIncapacitated(ent.Owner);
    }
    /// <summary>
    /// Маршрутизирует запуск конкретной галлюцинации на сервере или клиенте и блокирует наложение новых ивентов на время её действия.
    /// </summary>
    public void TriggerHallucinationByType(
        EntityUid target,
        SchizophreniaComponent comp,
        ICommonSession session,
        HallucinationType type,
        string? customText = null,
        bool recordRoundLimit = false)
    {
        var duration = 0f;
        var variant = 0;

        switch (type)
        {
            case HallucinationType.SpaceTeleport:
                duration = _random.NextFloat(comp.MinSpaceDuration, comp.MaxSpaceDuration);
                RaiseNetworkEvent(new SchizophreniaHallucinationEvent(type, GetNetEntity(target), duration), session);
                break;

            case HallucinationType.EnemyAppear:
                duration = comp.MaxAttackerDuration;
                TrySpawnServerAttacker(target, comp, isCritter: false);
                break;

            case HallucinationType.CritterAttack:
                duration = comp.MaxAttackerDuration;
                TrySpawnServerAttacker(target, comp, isCritter: true);
                break;

            case HallucinationType.FakeSuicide:
                duration = comp.FakeSuicideWaitTimeout;
                SpawnFakeSuicide(target, comp);
                break;

            case HallucinationType.EyeInterface:
                duration = _random.NextFloat(comp.MinEyeUiDuration, comp.MaxEyeUiDuration);
                RaiseNetworkEvent(new SchizophreniaHallucinationEvent(type, GetNetEntity(target), duration, customText), session);
                duration += comp.EyeUiFadeOutDuration;
                break;

            case HallucinationType.RusherPhantom:
                duration = comp.RusherMaxDuration;
                SpawnRusherPhantom(target, comp);
                break;

            case HallucinationType.SpeechReplace:
                duration = comp.SpeechReplaceDuration;
                RaiseNetworkEvent(new SchizophreniaHallucinationEvent(type, GetNetEntity(target), duration, customText), session);
                break;

            case HallucinationType.BrainTickle:
                variant = PickAvailableBrainTickleVariant(comp, recordRoundLimit);
                duration = variant switch
                {
                    1 => comp.BrainTickle1Duration,
                    2 => comp.BrainTickle2Duration,
                    _ => comp.BrainTickle3Duration
                };
                RaiseNetworkEvent(new SchizophreniaHallucinationEvent(type, GetNetEntity(target), duration, customText, variant), session);
                break;

            case HallucinationType.BloodyCorpses:
                var corpsesDuration = _random.NextFloat(comp.MinCorpsesDuration, comp.MaxCorpsesDuration);
                SpawnBloodyCorpses(target, comp, corpsesDuration);
                RaiseNetworkEvent(new SchizophreniaHallucinationEvent(type, GetNetEntity(target), corpsesDuration), session);
                duration = corpsesDuration + comp.CorpsesFadeOutDuration;
                break;

            case HallucinationType.PhantomAirlockSteps:
                duration = 0.45f + comp.PhantomStepCount * comp.PhantomStepInterval + 1.5f;
                RaiseNetworkEvent(new SchizophreniaHallucinationEvent(type, GetNetEntity(target), 0f, customText), session);
                break;

            case HallucinationType.TeslaApproach:
                duration = comp.PhantomTeslaMaxDuration;
                RaiseNetworkEvent(new SchizophreniaHallucinationEvent(type, GetNetEntity(target), 0f, customText), session);
                break;

            default:
                duration = 4f;
                RaiseNetworkEvent(new SchizophreniaHallucinationEvent(type, GetNetEntity(target), 0f, customText), session);
                break;
        }

        comp.ActiveHallucinationEndTime = _timing.CurTime + TimeSpan.FromSeconds(Math.Max(duration, 3f));

        if (recordRoundLimit && OneTimePerRoundEvents.Contains(type))
            comp.TriggeredOneTimeEvents.Add(type);
    }

    private void ProcessTierTimers(Entity<SchizophreniaComponent> ent, ICommonSession session, TimeSpan now)
    {
        var comp = ent.Comp;
        var heavyReady = now >= comp.NextHeavyEpisodeTime;
        var mediumReady = now >= comp.NextMediumEpisodeTime;
        var lightReady = now >= comp.NextLightEpisodeTime;

        if (!heavyReady && !mediumReady && !lightReady)
            return;

        if (!CanTriggerEpisode(ent) || HasActiveHallucination(ent.Owner, comp, now))
        {
            var retry = now + TimeSpan.FromSeconds(comp.OverlapRetryDelay);
            if (heavyReady)
                comp.NextHeavyEpisodeTime = retry;
            if (mediumReady)
                comp.NextMediumEpisodeTime = retry;
            if (lightReady)
                comp.NextLightEpisodeTime = retry;
            return;
        }

        // Приоритет: тяжёлые -> средние -> лёгкие. Если сработал старший тир, младшие сдвигаются.
        if (heavyReady)
        {
            comp.NextHeavyEpisodeTime = now + TimeSpan.FromSeconds(comp.HeavyEpisodeInterval);
            if (TryTriggerTierEpisode(ent, session, HallucinationTier.Heavy))
            {
                if (mediumReady)
                    comp.NextMediumEpisodeTime = now + TimeSpan.FromSeconds(comp.OverlapRetryDelay);
                if (lightReady)
                    comp.NextLightEpisodeTime = now + TimeSpan.FromSeconds(comp.OverlapRetryDelay);
                return;
            }
        }

        if (mediumReady)
        {
            comp.NextMediumEpisodeTime = now + TimeSpan.FromSeconds(comp.MediumEpisodeInterval);
            if (TryTriggerTierEpisode(ent, session, HallucinationTier.Medium))
            {
                if (lightReady)
                    comp.NextLightEpisodeTime = now + TimeSpan.FromSeconds(comp.OverlapRetryDelay);
                return;
            }
        }

        if (lightReady)
        {
            comp.NextLightEpisodeTime = now + TimeSpan.FromSeconds(comp.LightEpisodeInterval);
            TryTriggerTierEpisode(ent, session, HallucinationTier.Light);
        }
    }

    private bool HasActiveHallucination(EntityUid viewer, SchizophreniaComponent comp, TimeSpan now)
    {
        if (now < comp.ActiveHallucinationEndTime)
            return true;

        var query = EntityQueryEnumerator<HallucinationEntityComponent>();
        while (query.MoveNext(out _, out var hallu))
        {
            if (hallu.Viewer == viewer)
                return true;
        }

        return false;
    }

    private bool TryTriggerTierEpisode(
        Entity<SchizophreniaComponent> ent,
        ICommonSession session,
        HallucinationTier tier,
        bool ignoreChance = false)
    {
        var comp = ent.Comp;
        var chance = tier switch
        {
            HallucinationTier.Light => comp.LightEpisodeChance,
            HallucinationTier.Medium => comp.MediumEpisodeChance,
            HallucinationTier.Heavy => comp.HeavyEpisodeChance,
            _ => 1f
        };

        if (!ignoreChance && !_random.Prob(chance))
            return false;

        var candidates = BuildCandidatesForTier(ent.Owner, comp, tier);
        if (candidates.Count == 0)
            return false;

        var chosen = _random.Pick(candidates);
        _damageable.TryChangeDamage(ent.Owner, comp.EpisodeDamage, ignoreResistances: true);
        TriggerHallucinationByType(ent.Owner, comp, session, chosen, recordRoundLimit: true);
        return true;
    }

    private List<HallucinationType> BuildCandidatesForTier(EntityUid viewer, SchizophreniaComponent comp, HallucinationTier tier)
    {
        var source = tier switch
        {
            HallucinationTier.Light => LightHallucinations,
            HallucinationTier.Medium => MediumHallucinations,
            HallucinationTier.Heavy => HeavyHallucinations,
            _ => LightHallucinations
        };

        var result = new List<HallucinationType>(source.Length);
        foreach (var type in source)
        {
            if (OneTimePerRoundEvents.Contains(type) && comp.TriggeredOneTimeEvents.Contains(type))
                continue;

            if (type == HallucinationType.BrainTickle && comp.UsedBrainTickleVariants.Count >= 3)
                continue;

            if (type == HallucinationType.PhantomAirlockSteps && HasOtherPlayersNearby(viewer, comp.EmptyAreaRadius))
                continue;

            if (type == HallucinationType.SpaceTeleport && !_random.Prob(comp.SpaceHallucinationWeightChance))
                continue;

            result.Add(type);
        }

        return result;
    }

    private int PickAvailableBrainTickleVariant(SchizophreniaComponent comp, bool recordRoundLimit)
    {
        var available = new List<int>(3);
        for (var i = 1; i <= 3; i++)
        {
            if (!comp.UsedBrainTickleVariants.Contains(i))
                available.Add(i);
        }

        if (available.Count == 0)
            return _random.Next(1, 4);

        var picked = _random.Pick(available);
        if (recordRoundLimit)
            comp.UsedBrainTickleVariants.Add(picked);

        return picked;
    }

    private bool HasOtherPlayersNearby(EntityUid player, float radius)
    {
        var coords = _transform.GetMapCoordinates(player);
        foreach (var mob in _lookup.GetEntitiesInRange<MobStateComponent>(coords, radius))
        {
            if (mob.Owner == player)
                continue;

            if (HasComp<ActorComponent>(mob.Owner) && !_mobState.IsDead(mob.Owner, mob.Comp))
                return true;
        }

        return false;
    }
}
