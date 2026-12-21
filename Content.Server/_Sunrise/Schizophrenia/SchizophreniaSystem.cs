using Content.Shared._Sunrise.Schizophrenia;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.Examine;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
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
    [Dependency] private ExamineSystemShared _examine = default!;

    private static readonly HallucinationType[] RegularHallucinations =
    [
        HallucinationType.EnemyAppear,
        HallucinationType.FakeSuicide,
        HallucinationType.VoiceInHead,
        HallucinationType.CritterAttack,
        HallucinationType.FakeSpeech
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

        var query = EntityQueryEnumerator<SchizophreniaComponent, ActorComponent>();
        while (query.MoveNext(out var uid, out var comp, out var actor))
        {
            if (_timing.CurTime >= comp.NextSpaceCheckTime)
            {
                TryTriggerSpaceIllusion((uid, comp), actor.PlayerSession);
                comp.NextSpaceCheckTime = _timing.CurTime + TimeSpan.FromSeconds(comp.SpaceCheckInterval);
            }

            if (_timing.CurTime >= comp.NextEpisodeTime)
            {
                TryTriggerEpisode((uid, comp), actor.PlayerSession);
                ScheduleNext(comp);
            }
        }
    }

    [SubscribeLocalEvent]
    private void OnStartup(Entity<SchizophreniaComponent> ent, ref ComponentStartup args)
    {
        ScheduleNext(ent.Comp);
        ent.Comp.NextSpaceCheckTime = _timing.CurTime + TimeSpan.FromSeconds(ent.Comp.SpaceCheckInterval);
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

        CleanupAllHallucinationsForViewer(ent.Owner);

        if (TryComp<ActorComponent>(ent.Owner, out var actor))
            RaiseNetworkEvent(new SchizophreniaClearEffectsEvent(), actor.PlayerSession);

        RemComp<SchizophreniaComponent>(ent.Owner);
    }

    private void OnPlayerDetached(PlayerDetachedEvent args)
    {
        if (!HasComp<SchizophreniaComponent>(args.Entity))
            return;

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
    /// Пытается вызвать обычный приступ галлюцинаций у указанной сущности.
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
    /// Выполняет обычный приступ: наносит урон и запускает галлюцинацию.
    /// </summary>
    public void DoTriggerEpisode(Entity<SchizophreniaComponent> ent, ICommonSession session)
    {
        _damageable.TryChangeDamage(ent.Owner, ent.Comp.EpisodeDamage, ignoreResistances: true);

        var type = _random.Pick(RegularHallucinations);
        TriggerHallucinationByType(ent, session, type);
    }

    /// <summary>
    /// Маршрутизирует запуск конкретной галлюцинации на сервере или клиенте.
    /// </summary>
    public void TriggerHallucinationByType(Entity<SchizophreniaComponent> ent, ICommonSession session, HallucinationType type, string? customText = null)
    {
        switch (type)
        {
            case HallucinationType.SpaceTeleport:
                DoTriggerSpaceIllusion(ent, session);
                break;

            case HallucinationType.EnemyAppear:
                TrySpawnServerAttacker(ent, isCritter: false);
                break;

            case HallucinationType.CritterAttack:
                TrySpawnServerAttacker(ent, isCritter: true);
                break;

            case HallucinationType.FakeSuicide:
                SpawnFakeSuicide(ent);
                break;

            default:
                RaiseNetworkEvent(new SchizophreniaHallucinationEvent(type, GetNetEntity(ent.Owner), 0f, customText), session);
                break;
        }
    }

    /// <summary>
    /// Пытается запустить иллюзию выброса в космос с учётом счётчика неудачных попыток.
    /// </summary>
    /// <returns>True, если иллюзия сработала.</returns>
    public bool TryTriggerSpaceIllusion(Entity<SchizophreniaComponent> ent, ICommonSession session)
    {
        if (!CanTriggerSpaceIllusion(ent))
            return false;

        var guaranteed = ent.Comp.SpaceFailedAttempts >= ent.Comp.MaxSpaceFailedAttempts;
        if (!guaranteed && !_random.Prob(ent.Comp.SpaceIllusionChance))
        {
            ent.Comp.SpaceFailedAttempts++;
            return false;
        }

        ent.Comp.SpaceFailedAttempts = 0;
        DoTriggerSpaceIllusion(ent, session);
        return true;
    }

    /// <summary>
    /// Проверяет, может ли персонаж испытать иллюзию космоса.
    /// </summary>
    /// <returns>True, если персонаж дееспособен.</returns>
    public bool CanTriggerSpaceIllusion(Entity<SchizophreniaComponent> ent)
    {
        return !_mobState.IsIncapacitated(ent.Owner);
    }

    /// <summary>
    /// Наносит урон мозгу и отправляет клиенту команду включить иллюзию космоса на случайное время.
    /// </summary>
    public void DoTriggerSpaceIllusion(Entity<SchizophreniaComponent> ent, ICommonSession session)
    {
        _damageable.TryChangeDamage(ent.Owner, ent.Comp.EpisodeDamage, ignoreResistances: true);

        var duration = _random.NextFloat(ent.Comp.MinSpaceDuration, ent.Comp.MaxSpaceDuration);
        var ev = new SchizophreniaHallucinationEvent(HallucinationType.SpaceTeleport, GetNetEntity(ent.Owner), duration);
        RaiseNetworkEvent(ev, session);
    }

    private void ScheduleNext(SchizophreniaComponent comp)
    {
        var delay = _random.NextFloat(comp.MinInterval, comp.MaxInterval);
        comp.NextEpisodeTime = _timing.CurTime + TimeSpan.FromSeconds(delay);
    }
}
