using System.Numerics;
using Content.Server._Sunrise.TileAttacks;
using Content.Server.NPC;
using Content.Server.NPC.HTN;
using Content.Server.NPC.Systems;
using Content.Shared._Sunrise.Encounters;
using Content.Shared.Damage.Systems;
using Content.Shared.FixedPoint;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Whitelist;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Physics.Components;
using Robust.Shared.Player;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._Sunrise.Encounters;

/// <summary>
/// Ведёт бой с боссом от пробуждения до смерти или возвращения домой. Всё считается здесь, а не в ИИ:
/// когда игроки уходят, ИИ засыпает и сам домой не вернулся бы.
/// </summary>
public sealed partial class BossEncounterSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private BossMoveSystem _moves = default!;
    [Dependency] private DamageableSystem _damageable = default!;
    [Dependency] private EntityWhitelistSystem _whitelist = default!;
    [Dependency] private HTNSystem _htn = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private MobThresholdSystem _threshold = default!;
    [Dependency] private NPCSystem _npc = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private TileAttackSystem _tileAttack = default!;

    [Dependency] private EntityQuery<PhysicsComponent> _physicsQuery = default!;

    private static readonly TimeSpan CheckInterval = TimeSpan.FromSeconds(0.5);
    private static readonly TimeSpan ShieldInterval = TimeSpan.FromSeconds(0.5);

    private readonly List<Entity<BossEncounterComponent>> _due = new();

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<BossEncounterComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<BossEncounterComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<BossEncounterComponent, BeforeDamageChangedEvent>(OnBeforeDamageChanged);
        SubscribeLocalEvent<BossEncounterComponent, MobStateChangedEvent>(OnMobStateChanged);

        // Раньше самого урона, чтобы участником стал и тот, чей единственный удар добил босса.
        SubscribeLocalEvent<BossEncounterComponent, DamageDealtEvent>(
            OnDamageDealt,
            before: [typeof(DamageableSystem)]);
    }

    private void OnMapInit(Entity<BossEncounterComponent> ent, ref MapInitEvent args)
    {
        SetAiEnabled(ent, false);
    }

    private void OnShutdown(Entity<BossEncounterComponent> ent, ref ComponentShutdown args)
    {
        if (!TerminatingOrDeleted(ent))
            _moves.Stop(ent);
    }

    private void OnBeforeDamageChanged(Entity<BossEncounterComponent> ent, ref BeforeDamageChangedEvent args)
    {
        if (args.Cancelled || !args.Damage.AnyPositive() || _mobState.IsDead(ent))
            return;

        // В бою, где все ушли с арены, босс стоит без дела, и добивать его так тоже нельзя.
        if (args.Origin is { } origin && !TerminatingOrDeleted(origin) && !CanBeHurtBy(ent, origin) ||
            ent.Comp.State == BossEncounterState.Fighting && ent.Comp.Targets.Count == 0)
        {
            args.Cancelled = true;
            ShowShield(ent);
            return;
        }

        if (ent.Comp.State is BossEncounterState.Waking or BossEncounterState.Fighting)
            return;

        // Пока на арене никого нет, босса не добить турелью или погодой.
        RefreshTargets(ent);
        if (ent.Comp.Targets.Count == 0)
            args.Cancelled = true;
        else if (ent.Comp.State == BossEncounterState.Dormant)
            Wake(ent);
    }

    private void OnDamageDealt(Entity<BossEncounterComponent> ent, ref DamageDealtEvent args)
    {
        if (ent.Comp.State is not (BossEncounterState.Waking or BossEncounterState.Fighting))
            return;

        if (args.Origin is { } origin &&
            origin != ent.Owner &&
            HasComp<ActorComponent>(origin) &&
            args.Damage.AnyPositive())
            Remember(ent, origin);
    }

    private void OnMobStateChanged(Entity<BossEncounterComponent> ent, ref MobStateChangedEvent args)
    {
        if (args.NewMobState != MobState.Dead)
            return;

        var participants = new List<EntityUid>();
        foreach (var (uid, lastActive) in ent.Comp.Participants)
        {
            if (!TerminatingOrDeleted(uid) && IsRemembered(ent, lastActive))
                participants.Add(uid);
        }

        _moves.Stop(ent);
        ForgetFight(ent);

        if (ent.Comp.DeathAttack is { } attack)
            _tileAttack.TryStart(ent, Transform(ent).Coordinates, null, attack);

        var ev = new BossDefeatedEvent(ent, participants);
        RaiseLocalEvent(ent, ref ev, true);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        // События боя могут создать нового босса, а добавлять компонент во время перебора нельзя.
        _due.Clear();
        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<BossEncounterComponent>();
        while (query.MoveNext(out var uid, out var comp))
        {
            if (now < comp.NextCheck)
                continue;

            comp.NextCheck = now + CheckInterval;
            _due.Add((uid, comp));
        }

        foreach (var ent in _due)
        {
            if (!TerminatingOrDeleted(ent) && !_mobState.IsDead(ent))
                Check(ent);
        }
    }

    /// <summary>
    /// Доля оставшегося у босса здоровья от 0 до 1.
    /// </summary>
    public float GetHealthShare(EntityUid boss)
    {
        if (!_threshold.TryGetDeadThreshold(boss, out var health) || health.Value <= FixedPoint2.Zero)
            return 1f;

        return Math.Clamp(1f - _damageable.GetTotalDamage(boss).Float() / health.Value.Float(), 0f, 1f);
    }

    /// <summary>
    /// Случайная цель на арене, но не <paramref name="current"/>. Пусто, если других нет.
    /// </summary>
    public EntityUid? PickOtherTarget(BossEncounterComponent encounter, EntityUid? current)
    {
        EntityUid? chosen = null;
        var count = 0;
        foreach (var target in encounter.Targets)
        {
            if (target != current && _random.Next(++count) == 0)
                chosen = target;
        }

        return chosen;
    }

    private void Check(Entity<BossEncounterComponent> ent)
    {
        RefreshTargets(ent);

        switch (ent.Comp.State)
        {
            case BossEncounterState.Dormant:
                CheckSleep(ent);
                break;

            case BossEncounterState.Waking:
                if (_timing.CurTime >= ent.Comp.WakeEnd)
                    StartFight(ent);
                break;

            case BossEncounterState.Fighting:
                CheckFight(ent);
                break;

            case BossEncounterState.Returning:
                CheckReturn(ent);
                break;
        }
    }

    private void CheckSleep(Entity<BossEncounterComponent> ent)
    {
        if (!IsAnyoneClose(ent))
        {
            ent.Comp.Noticed = null;
            return;
        }

        var now = _timing.CurTime;
        ent.Comp.Noticed ??= now;
        if (now >= ent.Comp.Noticed + ent.Comp.WakeDelay)
            Wake(ent);
    }

    private void Wake(Entity<BossEncounterComponent> ent)
    {
        ent.Comp.State = BossEncounterState.Waking;
        ent.Comp.WakeEnd = _timing.CurTime + ent.Comp.WakeTime;
        ent.Comp.Home = Transform(ent).Coordinates;
        _threshold.TryGetDeadThreshold(ent, out ent.Comp.BaseHealth);

        _appearance.SetData(ent, BossVisuals.State, BossVisualState.Waking);
        _audio.PlayPvs(ent.Comp.WakeSound, ent);

        if (ent.Comp.WakeAttack is { } attack)
            _tileAttack.TryStart(ent, ent.Comp.Home, null, attack);
    }

    private void StartFight(Entity<BossEncounterComponent> ent)
    {
        EnterFight(ent);

        var ev = new BossFightStartedEvent(ent);
        RaiseLocalEvent(ent, ref ev, true);
    }

    private void EnterFight(Entity<BossEncounterComponent> ent)
    {
        ent.Comp.State = BossEncounterState.Fighting;
        ent.Comp.LastTargetTime = _timing.CurTime;
        _appearance.SetData(ent, BossVisuals.State, BossVisualState.Normal);

        // ИИ включается последним, чтобы его первый план был уже с целью.
        CheckFight(ent);
        SetAiEnabled(ent, true);
        _moves.Start(ent);
    }

    private void CheckFight(Entity<BossEncounterComponent> ent)
    {
        var now = _timing.CurTime;
        if (ent.Comp.Targets.Count > 0)
        {
            ent.Comp.LastTargetTime = now;
            foreach (var target in ent.Comp.Targets)
            {
                Remember(ent, target);
            }

            GrowHealth(ent);
        }
        else if (now > ent.Comp.LastTargetTime + ent.Comp.ResetDelay)
        {
            ReturnHome(ent);
            return;
        }

        UpdateTarget(ent);
        KeepInArena(ent);
    }

    private void ReturnHome(Entity<BossEncounterComponent> ent)
    {
        // Сначала приём: обрываясь, он включает боссу ИИ обратно.
        _moves.Stop(ent);
        SetAiEnabled(ent, false);
        SetTarget(ent, null);

        ent.Comp.State = BossEncounterState.Returning;
        MoveHome(ent);
        Heal(ent, _damageable.GetTotalDamage(ent.Owner).Float() * ent.Comp.ReturnHeal);
    }

    private void CheckReturn(Entity<BossEncounterComponent> ent)
    {
        if (ent.Comp.Targets.Count > 0)
        {
            EnterFight(ent);
            return;
        }

        if (_timing.CurTime >= ent.Comp.LastTargetTime + ent.Comp.FullResetDelay)
        {
            ResetFight(ent);
            return;
        }

        if (_threshold.TryGetDeadThreshold(ent, out var health))
            Heal(ent, health.Value.Float() * ent.Comp.ReturnHealPerSecond * (float) CheckInterval.TotalSeconds);
    }

    private void ResetFight(Entity<BossEncounterComponent> ent)
    {
        // Именно в таком порядке: с прежним уроном босс не пережил бы возврата здоровья к исходному.
        _damageable.ClearAllDamage(ent.Owner);
        ForgetFight(ent);

        var ev = new BossFightResetEvent(ent);
        RaiseLocalEvent(ent, ref ev, true);
    }

    /// <summary>
    /// Возвращает босса в состояние до боя. Полученный урон остаётся.
    /// </summary>
    private void ForgetFight(Entity<BossEncounterComponent> ent)
    {
        SetAiEnabled(ent, false);
        SetTarget(ent, null);
        _appearance.SetData(ent, BossVisuals.State, BossVisualState.Normal);

        ent.Comp.State = BossEncounterState.Dormant;
        ent.Comp.Noticed = null;
        ent.Comp.Participants.Clear();
        ent.Comp.CountedParticipants = 1;

        if (ent.Comp.BaseHealth is { } health)
            _threshold.SetMobStateThreshold(ent, health, MobState.Dead);

        ent.Comp.BaseHealth = null;
    }

    private void Heal(Entity<BossEncounterComponent> ent, float amount)
    {
        _damageable.HealDistributed(ent.Owner, -amount);
    }

    private void Remember(Entity<BossEncounterComponent> ent, EntityUid player)
    {
        ent.Comp.Participants[player] = _timing.CurTime;
    }

    private bool IsRemembered(Entity<BossEncounterComponent> ent, TimeSpan lastActive)
    {
        return _timing.CurTime <= lastActive + ent.Comp.ParticipantMemory;
    }

    /// <summary>
    /// Прибавляет здоровье за новых участников. Во время боя оно никогда не уменьшается.
    /// </summary>
    private void GrowHealth(Entity<BossEncounterComponent> ent)
    {
        var count = 0;
        foreach (var lastActive in ent.Comp.Participants.Values)
        {
            if (IsRemembered(ent, lastActive))
                count++;
        }

        var added = Math.Min(count, ent.Comp.MaxExtra + 1) - ent.Comp.CountedParticipants;
        if (added <= 0 || !_threshold.TryGetDeadThreshold(ent, out var health))
            return;

        // Только к оставшейся доле, иначе пятый игрок под конец боя сделал бы хуже всем.
        var bonus = MathF.Round(ent.Comp.HealthPerExtra * added * GetHealthShare(ent));
        ent.Comp.CountedParticipants += added;
        _threshold.SetMobStateThreshold(ent, health.Value + bonus, MobState.Dead);
    }

    private void UpdateTarget(Entity<BossEncounterComponent> ent)
    {
        var now = _timing.CurTime;
        var target = ent.Comp.Target;
        var valid = target is { } current && ent.Comp.Targets.Contains(current);
        if (!valid || now >= ent.Comp.NextTargetSwitch)
        {
            ent.Comp.NextTargetSwitch = now + ent.Comp.TargetSwitchDelay;
            target = PickOtherTarget(ent.Comp, target) ?? (valid ? target : null);
        }

        // Прежняя цель тоже задаётся заново: она могла сесть в машину или выйти из неё.
        SetTarget(ent, target);
    }

    private void SetTarget(Entity<BossEncounterComponent> ent, EntityUid? target)
    {
        ent.Comp.Target = target;

        var body = target is { } player ? GetExposedBody(player) : null;
        if (ent.Comp.TargetBody == body)
            return;

        ent.Comp.TargetBody = body;
        if (!TryComp<HTNComponent>(ent, out var htn))
            return;

        _npc.SetBlackboard(ent, NPCBlackboard.CurrentOrderedTarget, body ?? EntityUid.Invalid, htn);
        if (!htn.Enabled)
            return;

        // Новый план с той же веткой старый не вытесняет, и босс гнался бы за прежней целью.
        _htn.SetHTNEnabled((ent, htn), false);
        _htn.SetHTNEnabled((ent, htn), true);
    }

    private void SetAiEnabled(EntityUid boss, bool enabled)
    {
        if (TryComp<HTNComponent>(boss, out var htn))
            _htn.SetHTNEnabled((boss, htn), enabled);
    }

    private void ShowShield(Entity<BossEncounterComponent> ent)
    {
        var now = _timing.CurTime;
        if (ent.Comp.ShieldEffect is not { } effect || now < ent.Comp.NextShield)
            return;

        ent.Comp.NextShield = now + ShieldInterval;
        SpawnAttachedTo(effect, new EntityCoordinates(ent, Vector2.Zero));
    }
}
