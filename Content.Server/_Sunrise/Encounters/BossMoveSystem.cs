using Content.Server._Sunrise.TileAttacks;
using Content.Server.NPC.HTN;
using Content.Shared._Sunrise.Encounters;
using Content.Shared.ActionBlocker;
using Content.Shared.Damage.Systems;
using Content.Shared.Examine;
using Content.Shared.Movement.Events;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Player;
using Robust.Shared.Random;
using Robust.Shared.Timing;
using ActiveBoss = Robust.Shared.GameObjects.Entity<
    Content.Server._Sunrise.Encounters.ActiveBossMovesComponent,
    Content.Server._Sunrise.Encounters.BossMovesComponent,
    Content.Server._Sunrise.Encounters.BossEncounterComponent>;

namespace Content.Server._Sunrise.Encounters;

/// <summary>
/// Выбирает и выполняет приёмы боссов. Ходит и бьёт в ближнем бою босс по-прежнему силами HTN.
/// </summary>
public sealed partial class BossMoveSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private ActionBlockerSystem _actionBlocker = default!;
    [Dependency] private BossEncounterSystem _encounter = default!;
    [Dependency] private ExamineSystemShared _examine = default!;
    [Dependency] private HTNSystem _htn = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedPhysicsSystem _physics = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private TileAttackChaserSystem _chaser = default!;
    [Dependency] private TileAttackSystem _tileAttack = default!;

    [Dependency] private EntityQuery<PhysicsComponent> _physicsQuery = default!;

    private static readonly TimeSpan SightInterval = TimeSpan.FromSeconds(0.5);

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<ActiveBossMovesComponent, ComponentShutdown>(OnActiveShutdown);
        SubscribeLocalEvent<ActiveBossMovesComponent, UpdateCanMoveEvent>(OnUpdateCanMove);
        SubscribeLocalEvent<ActiveBossMovesComponent, BeforeDamageChangedEvent>(OnBeforeDamageChanged);
        SubscribeLocalEvent<BossMovesComponent, ComponentShutdown>(OnMovesShutdown);
    }

    private void OnActiveShutdown(Entity<ActiveBossMovesComponent> ent, ref ComponentShutdown args)
    {
        if (TerminatingOrDeleted(ent))
            return;

        ent.Comp.Frames.Clear();
        UpdateStance(ent);
    }

    private void OnUpdateCanMove(Entity<ActiveBossMovesComponent> ent, ref UpdateCanMoveEvent args)
    {
        if (ent.Comp.Stance >= BossStance.Rooted)
            args.Cancel();
    }

    private void OnBeforeDamageChanged(Entity<ActiveBossMovesComponent> ent, ref BeforeDamageChangedEvent args)
    {
        // Лечение приходит тем же событием.
        if (ent.Comp.Stance >= BossStance.Phased && args.Damage.AnyPositive())
            args.Cancelled = true;
    }

    private void OnMovesShutdown(Entity<BossMovesComponent> ent, ref ComponentShutdown args)
    {
        if (!TerminatingOrDeleted(ent))
            Stop(ent);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var query = EntityQueryEnumerator<ActiveBossMovesComponent, BossMovesComponent, BossEncounterComponent>();
        while (query.MoveNext(out var uid, out var active, out var moves, out var encounter))
        {
            var boss = new ActiveBoss(uid, active, moves, encounter);
            active.Time += TimeSpan.FromSeconds(frameTime);

            UpdateSight(boss);

            if (active.Frames.Count == 0 && active.Time >= active.NextMove)
                TryStartMove(boss);

            RunFrames(boss);
        }
    }

    /// <summary>
    /// Босс вступил в бой и начинает выбирать приёмы. Без <see cref="BossMovesComponent"/> он только дерётся.
    /// </summary>
    public void Start(EntityUid boss)
    {
        if (HasComp<BossMovesComponent>(boss))
            EnsureComp<ActiveBossMovesComponent>(boss);
    }

    /// <summary>
    /// Обрывает приём на любой стадии и возвращает боссу всё, что приём отключил.
    /// </summary>
    public void Stop(EntityUid boss)
    {
        RemComp<ActiveBossMovesComponent>(boss);
    }

    /// <summary>
    /// Бесплотен ли босс прямо сейчас: летит или посреди телепортации.
    /// </summary>
    public bool IsPhased(EntityUid boss)
    {
        return TryComp<ActiveBossMovesComponent>(boss, out var active) && active.Stance >= BossStance.Phased;
    }

    private void UpdateSight(ActiveBoss boss)
    {
        var (uid, active, _, encounter) = boss;
        if (active.Time < active.NextSightCheck)
            return;

        active.NextSightCheck = active.Time + SightInterval;
        if (encounter.Target is not { } target || !IsTarget(encounter, target) || CanSee(uid, target, encounter))
            active.TargetSeen = active.Time;
    }

    private void TryStartMove(ActiveBoss boss)
    {
        var (uid, active, moves, encounter) = boss;

        // Если боссом управляет игрок, приёмы не должны вырывать у него управление.
        if (HasComp<ActorComponent>(uid) || encounter.Target is not { } target)
            return;

        RefreshHealth(boss);
        active.PauseMultiplier = 1f;
        active.ChasersStarted = 0;

        // Ничего не подошло — следующая попытка через обычную паузу, иначе шансы перебрасывались бы каждый тик.
        active.NextMove = active.Time + GetPause(boss);

        foreach (var entry in moves.Moves)
        {
            if (TryPush(boss, entry, target, active.Time))
                return;
        }
    }

    private bool TryPush(ActiveBoss boss, BossMoveEntry entry, EntityUid mainTarget, TimeSpan start)
    {
        var target = PickTarget(boss, entry, mainTarget);
        if (!CanUse(boss, entry, target) || !_random.Prob(Math.Clamp(GetChance(boss, entry), 0f, 1f)))
            return false;

        Push(boss, entry, target, start);
        return true;
    }

    private static void Push(ActiveBoss boss, BossMoveEntry entry, EntityUid target, TimeSpan start)
    {
        boss.Comp1.PauseMultiplier *= entry.PauseMultiplier;
        boss.Comp1.Frames.Add(new BossMoveFrame(entry, target, start));
    }

    private bool CanUse(ActiveBoss boss, BossMoveEntry entry, EntityUid target)
    {
        var (uid, active, _, encounter) = boss;
        if (active.Rage < entry.MinRage || active.Health > entry.MaxHealth || !IsTarget(encounter, target))
            return false;

        if (active.Cooldowns.TryGetValue(entry, out var ready) && active.Time < ready)
            return false;

        if (active.Time - active.TargetSeen < entry.HiddenFor)
            return false;

        var distance = GetDistance(uid, target);
        if (distance < entry.MinRange || distance > entry.MaxRange)
            return false;

        return !entry.LineOfSight || CanSee(uid, target, encounter);
    }

    private void RunFrames(ActiveBoss boss)
    {
        var active = boss.Comp1;
        while (active.Frames.Count > 0 && active.Frames[^1].Next <= active.Time)
        {
            var frame = active.Frames[^1];
            RefreshHealth(boss);
            var delay = RunStage(boss, frame);

            // Стадия могла закончить бой: компонент уже снят и вернул боссу всё сам.
            if (active.LifeStage > ComponentLifeStage.Running)
                return;

            // Время считается от плана, а не от текущего тика, поэтому длинные серии не отстают.
            if (delay is { } wait)
                frame.Next += wait;
            else
                Finish(boss, frame);

            UpdateStance(boss);
        }
    }

    private void Finish(ActiveBoss boss, BossMoveFrame frame)
    {
        var active = boss.Comp1;
        active.Frames.RemoveAt(active.Frames.Count - 1);

        var cooldown = frame.Entry.Cooldown + frame.Entry.CooldownPerRage * active.Rage;
        if (cooldown > TimeSpan.Zero)
            active.Cooldowns[frame.Entry] = frame.Next + cooldown;

        if (active.Frames.Count == 0)
        {
            active.NextMove = frame.Next + GetPause(boss) * active.PauseMultiplier;
            return;
        }

        var parent = active.Frames[^1];
        if (parent.Next < frame.Next)
            parent.Next = frame.Next;
    }

    /// <summary>
    /// Единственное место, где босс теряет и получает назад подвижность, ИИ, столкновения и уязвимость.
    /// Состояние каждый раз считается заново по выполняемым приёмам, поэтому любой их конец возвращает всё.
    /// </summary>
    private void UpdateStance(Entity<ActiveBossMovesComponent> ent)
    {
        var stance = BossStance.Free;
        var visual = BossVisualState.Normal;
        foreach (var frame in ent.Comp.Frames)
        {
            if (frame.Stance > stance)
                stance = frame.Stance;

            if (frame.Visual > visual)
                visual = frame.Visual;
        }

        _appearance.SetData(ent, BossVisuals.State, visual);

        if (ent.Comp.Stance == stance)
            return;

        ent.Comp.Stance = stance;
        _actionBlocker.UpdateCanMove(ent);
        SetAiEnabled(ent, stance < BossStance.Resting);
        SetSolid(ent, stance < BossStance.Phased);
    }

    private void SetAiEnabled(Entity<ActiveBossMovesComponent> ent, bool enabled)
    {
        if (!TryComp<HTNComponent>(ent, out var htn))
            return;

        if (!enabled && htn.Enabled)
        {
            ent.Comp.AiDisabled = true;
            _htn.SetHTNEnabled((ent, htn), false);
        }
        else if (enabled && ent.Comp.AiDisabled)
        {
            ent.Comp.AiDisabled = false;
            _htn.SetHTNEnabled((ent, htn), true);
        }
    }

    private void SetSolid(Entity<ActiveBossMovesComponent> ent, bool solid)
    {
        if (!_physicsQuery.TryComp(ent, out var body))
            return;

        if (!solid && body.CanCollide)
        {
            ent.Comp.CollisionDisabled = true;

            // Тело с ненулевой скоростью просыпается и само включает столкновения.
            _physics.ResetDynamics(ent, body);
            _physics.SetCanCollide(ent, false, body: body);
        }
        else if (solid && ent.Comp.CollisionDisabled)
        {
            ent.Comp.CollisionDisabled = false;
            _physics.SetCanCollide(ent, true, body: body);
        }
    }

    private void RefreshHealth(ActiveBoss boss)
    {
        var (uid, active, moves, _) = boss;
        active.Health = _encounter.GetHealthShare(uid);
        active.Rage = moves.RageFullAt > 0f ? Math.Clamp((1f - active.Health) / moves.RageFullAt, 0f, 1f) : 1f;
    }

    private EntityUid PickTarget(ActiveBoss boss, BossMoveEntry entry, EntityUid mainTarget)
    {
        if (entry.OtherTargetChance <= 0f || !_random.Prob(Math.Min(entry.OtherTargetChance, 1f)))
            return mainTarget;

        return _encounter.PickOtherTarget(boss.Comp3, mainTarget) ?? mainTarget;
    }

    /// <summary>
    /// Цель приёма. Если она выбыла, приём переключается на главную цель босса.
    /// </summary>
    private EntityUid? GetTarget(ActiveBoss boss, BossMoveFrame frame)
    {
        var encounter = boss.Comp3;
        if (IsTarget(encounter, frame.Target))
            return frame.Target;

        if (encounter.Target is not { } target || !IsTarget(encounter, target))
            return null;

        frame.Target = target;
        return target;
    }

    private bool IsTarget(BossEncounterComponent encounter, EntityUid uid)
    {
        return !TerminatingOrDeleted(uid) && encounter.Targets.Contains(uid);
    }

    private bool CanSee(EntityUid boss, EntityUid target, BossEncounterComponent encounter)
    {
        return _examine.InRangeUnOccluded(boss, target, encounter.Radius * 2f);
    }

    private float GetDistance(EntityUid boss, EntityUid target)
    {
        return (_transform.GetWorldPosition(target) - _transform.GetWorldPosition(boss)).Length();
    }

    private static float GetChance(ActiveBoss boss, BossMoveEntry entry)
    {
        return entry.Chance + entry.ChancePerRage * boss.Comp1.Rage;
    }

    private static TimeSpan GetPause(ActiveBoss boss)
    {
        return boss.Comp2.Pause + boss.Comp2.PausePerRage * boss.Comp1.Rage;
    }
}
