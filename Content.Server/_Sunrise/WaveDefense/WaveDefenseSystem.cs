using Content.Server._Sunrise.Helpers;
using Content.Shared.Damage.Systems;
using Content.Shared.EntityTable;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._Sunrise.WaveDefense;

/// <summary>
/// Насылает волны мобов на сущность, которую защищают игроки.
/// </summary>
/// <remarks>
/// Мобы выбирают цели сами, поэтому охраняемая сущность должна быть мобом враждебной им фракции.
/// </remarks>
public sealed partial class WaveDefenseSystem : EntitySystem
{
    [Dependency] private EntityTableSystem _entityTable = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SurroundingsSystem _surroundings = default!;

    [Dependency] private EntityQuery<ActiveWaveDefenseComponent> _activeQuery = default!;
    [Dependency] private EntityQuery<ActorComponent> _actorQuery = default!;

    private static readonly TimeSpan UpdateInterval = TimeSpan.FromSeconds(0.5);

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<ActiveWaveDefenseComponent, DamageDealtEvent>(OnTargetDamaged);
        SubscribeLocalEvent<ActiveWaveDefenseComponent, MobStateChangedEvent>(OnTargetStateChanged);
        SubscribeLocalEvent<ActiveWaveDefenseComponent, EntityTerminatingEvent>(OnTargetTerminating);
        SubscribeLocalEvent<WaveDefenseMobComponent, DamageDealtEvent>(OnMobDamaged);
    }

    private void OnTargetDamaged(Entity<ActiveWaveDefenseComponent> ent, ref DamageDealtEvent args)
    {
        // Отрицательный урон - это починка.
        if (args.Damage.GetTotal() < 0)
            AddDefender(ent.Comp, args.Origin);
    }

    private void OnMobDamaged(Entity<WaveDefenseMobComponent> ent, ref DamageDealtEvent args)
    {
        if (args.Damage.GetTotal() > 0 && _activeQuery.TryComp(ent.Comp.Target, out var active))
            AddDefender(active, args.Origin);
    }

    private void OnTargetStateChanged(Entity<ActiveWaveDefenseComponent> ent, ref MobStateChangedEvent args)
    {
        if (args.NewMobState == MobState.Dead)
            Stop(ent, false);
    }

    private void OnTargetTerminating(Entity<ActiveWaveDefenseComponent> ent, ref EntityTerminatingEvent args)
    {
        Stop(ent, false);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var query = EntityQueryEnumerator<ActiveWaveDefenseComponent>();
        while (query.MoveNext(out var uid, out var active))
        {
            if (_timing.CurTime < active.NextUpdate)
                continue;

            active.NextUpdate = _timing.CurTime + UpdateInterval;
            Advance((uid, active));
        }
    }

    /// <summary>
    /// Начинает оборону сущности.
    /// </summary>
    /// <returns>False, если её уже обороняют или она мертва.</returns>
    public bool TryStart(EntityUid target, ProtoId<WaveDefensePrototype> defense)
    {
        if (TerminatingOrDeleted(target)
            || _mobState.IsDead(target)
            || _activeQuery.HasComp(target)
            || !ProtoMan.Resolve(defense, out var prototype))
        {
            return false;
        }

        var active = AddComp<ActiveWaveDefenseComponent>(target);
        active.Defense = defense;
        active.NextUpdate = _timing.CurTime + prototype.StartDelay;
        return true;
    }

    /// <summary>
    /// Заканчивает оборону и сообщает об этом сущности через <see cref="WaveDefenseEndedEvent"/>.
    /// Оставшиеся мобы никуда не деваются.
    /// </summary>
    public void Stop(EntityUid target, bool success)
    {
        if (!_activeQuery.TryComp(target, out var active))
            return;

        var defenders = GetRemainingDefenders((target, active));
        RemComp<ActiveWaveDefenseComponent>(target);

        var ev = new WaveDefenseEndedEvent(success, defenders);
        RaiseLocalEvent(target, ref ev);
    }

    private void Advance(Entity<ActiveWaveDefenseComponent> ent)
    {
        if (ent.Comp.Pending.Count > 0)
        {
            if (_timing.CurTime >= ent.Comp.SpawnTime)
                SpawnPending(ent);

            return;
        }

        var defense = ProtoMan.Index(ent.Comp.Defense);
        RemoveLostMobs(ent, defense.Leash);
        if (ent.Comp.Mobs.Count > 0 && _timing.CurTime < ent.Comp.WaveEnd)
            return;

        // Вдали от игроков мобы засыпают, и без этой проверки волны проходили бы сами собой.
        if (_surroundings.CountPlayers(Transform(ent).Coordinates, defense.Leash) == 0)
            Stop(ent, false);
        else if (ent.Comp.Wave >= defense.Waves)
            Stop(ent, true);
        else
            StartWave(ent, defense);
    }

    private void StartWave(Entity<ActiveWaveDefenseComponent> ent, WaveDefensePrototype defense)
    {
        ent.Comp.Wave++;
        ent.Comp.SpawnTime = _timing.CurTime + defense.SpawnDelay;
        ent.Comp.WaveEnd = ent.Comp.SpawnTime + defense.WaveTimeout;

        _popup.PopupEntity(
            Loc.GetString("sunrise-wave-defense-wave", ("wave", ent.Comp.Wave), ("total", defense.Waves)),
            ent,
            PopupType.LargeCaution);

        var center = Transform(ent).Coordinates;
        var helpers = Math.Max(0, _surroundings.CountPlayers(center, defense.ParticipantRange) - 1);
        var size = (int) MathF.Ceiling(defense.MobsPerWave * (1f + defense.ExtraPerDefender * helpers));

        for (var i = 0; i < size; i++)
        {
            foreach (var mob in _entityTable.GetSpawns(defense.Mobs))
            {
                if (ent.Comp.Mobs.Count + ent.Comp.Pending.Count >= defense.MaxAlive)
                    return;

                // Если цель застроили со всех сторон, мобы лезут прямо из-под неё.
                _surroundings.TryFindFreeSpot(center,
                    defense.MinSpawnRange,
                    defense.MaxSpawnRange,
                    out var spot,
                    defense.PlayerClearance);

                Spawn(defense.SpawnEffect, spot);
                ent.Comp.Pending.Add((mob, spot));
            }
        }
    }

    private void SpawnPending(Entity<ActiveWaveDefenseComponent> ent)
    {
        for (var i = ent.Comp.Pending.Count - 1; i >= 0; i--)
        {
            // Запись убираем заранее: иначе моб, который не смог появиться, снова и снова повторял бы уже появившихся.
            var (prototype, spot) = ent.Comp.Pending[i];
            ent.Comp.Pending.RemoveAt(i);

            var mob = Spawn(prototype, spot);
            EnsureComp<WaveDefenseMobComponent>(mob).Target = ent;
            ent.Comp.Mobs.Add(mob);
        }
    }

    private void RemoveLostMobs(Entity<ActiveWaveDefenseComponent> ent, float leash)
    {
        var position = _transform.GetMapCoordinates(ent.Owner);
        for (var i = ent.Comp.Mobs.Count - 1; i >= 0; i--)
        {
            var mob = ent.Comp.Mobs[i];
            if (TerminatingOrDeleted(mob)
                || _mobState.IsDead(mob)
                || !position.InRange(_transform.GetMapCoordinates(mob), leash))
            {
                ent.Comp.Mobs.RemoveAt(i);
            }
        }
    }

    private void AddDefender(ActiveWaveDefenseComponent active, EntityUid? origin)
    {
        if (origin is { } player && _actorQuery.HasComp(player))
            active.Defenders.Add(player);
    }

    private List<EntityUid> GetRemainingDefenders(Entity<ActiveWaveDefenseComponent> ent)
    {
        var defenders = new List<EntityUid>();
        if (ent.Comp.Defenders.Count == 0)
            return defenders;

        var range = ProtoMan.Index(ent.Comp.Defense).ParticipantRange;
        var position = _transform.GetMapCoordinates(ent.Owner);

        foreach (var player in ent.Comp.Defenders)
        {
            if (!TerminatingOrDeleted(player)
                && _mobState.IsAlive(player)
                && position.InRange(_transform.GetMapCoordinates(player), range))
            {
                defenders.Add(player);
            }
        }

        return defenders;
    }
}

/// <summary>
/// Оборона закончилась. Приходит на сущность, которую защищали.
/// </summary>
/// <param name="Success">Отбиты ли все волны.</param>
/// <param name="Defenders">Живые игроки, которые били мобов или чинили цель и остались рядом.</param>
[ByRefEvent]
public readonly record struct WaveDefenseEndedEvent(bool Success, List<EntityUid> Defenders);
