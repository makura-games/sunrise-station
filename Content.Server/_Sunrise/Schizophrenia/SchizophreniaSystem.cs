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

    private static readonly HallucinationType[] AllHallucinations = Enum.GetValues<HallucinationType>();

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

        var query = EntityQueryEnumerator<SchizophreniaComponent, ActorComponent>();
        while (query.MoveNext(out var uid, out var comp, out var actor))
        {
            if (_timing.CurTime < comp.NextEpisodeTime)
                continue;

            TryTriggerEpisode((uid, comp), actor.PlayerSession);
            ScheduleNext(comp);
        }
    }

    [SubscribeLocalEvent]
    private void OnStartup(Entity<SchizophreniaComponent> ent, ref ComponentStartup args)
    {
        ScheduleNext(ent.Comp);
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
    /// Пытается вызвать приступ галлюцинаций у указанной сущности.
    /// </summary>
    /// <returns>True, если приступ успешно запущен.</returns>
    public bool TryTriggerEpisode(Entity<SchizophreniaComponent> ent, ICommonSession session)
    {
        if (!CanTriggerEpisode(ent))
            return false;

        DoTriggerEpisode(ent, session);
        return true;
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
    /// Выполняет приступ: наносит урон и выбирает случайный ивент из всех доступных типов.
    /// </summary>
    public void DoTriggerEpisode(Entity<SchizophreniaComponent> ent, ICommonSession session)
    {
        _damageable.TryChangeDamage(ent.Owner, ent.Comp.EpisodeDamage, ignoreResistances: true);

        var candidates = new List<HallucinationType>(AllHallucinations);
        candidates.Remove(HallucinationType.SpeechReplace);
        if (HasOtherPlayersNearby(ent.Owner, ent.Comp.EmptyAreaRadius))
            candidates.Remove(HallucinationType.PhantomAirlockSteps);

        var type = _random.Pick(candidates);
        TriggerHallucinationByType(ent.Owner, ent.Comp, session, type);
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


    /// <summary>
    /// Маршрутизирует запуск конкретной галлюцинации на сервере или клиенте.
    /// </summary>
    public void TriggerHallucinationByType(EntityUid target, SchizophreniaComponent comp, ICommonSession session, HallucinationType type, string? customText = null)
    {
        switch (type)
        {
            case HallucinationType.SpaceTeleport:
                var spaceDuration = _random.NextFloat(comp.MinSpaceDuration, comp.MaxSpaceDuration);
                RaiseNetworkEvent(new SchizophreniaHallucinationEvent(type, GetNetEntity(target), spaceDuration), session);
                break;

            case HallucinationType.EnemyAppear:
                TrySpawnServerAttacker(target, comp, isCritter: false);
                break;

            case HallucinationType.CritterAttack:
                TrySpawnServerAttacker(target, comp, isCritter: true);
                break;

            case HallucinationType.FakeSuicide:
                SpawnFakeSuicide(target, comp);
                break;

            case HallucinationType.EyeInterface:
                var eyeDuration = _random.NextFloat(comp.MinEyeUiDuration, comp.MaxEyeUiDuration);
                RaiseNetworkEvent(new SchizophreniaHallucinationEvent(type, GetNetEntity(target), eyeDuration, customText), session);
                break;
            case HallucinationType.RusherPhantom:
                SpawnRusherPhantom(target, comp);
                break;

            default:
                RaiseNetworkEvent(new SchizophreniaHallucinationEvent(type, GetNetEntity(target), 0f, customText), session);
                break;

            case HallucinationType.BloodyCorpses:
                var corpsesDuration = _random.NextFloat(comp.MinCorpsesDuration, comp.MaxCorpsesDuration);
                SpawnBloodyCorpses(target, comp, corpsesDuration);
                RaiseNetworkEvent(new SchizophreniaHallucinationEvent(type, GetNetEntity(target), corpsesDuration), session);
                break;
        }
    }

    private void ScheduleNext(SchizophreniaComponent comp)
    {
        comp.NextEpisodeTime = _timing.CurTime + TimeSpan.FromSeconds(comp.EpisodeInterval);
    }
}
