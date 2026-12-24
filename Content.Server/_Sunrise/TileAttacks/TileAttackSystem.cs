using System.Numerics;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Destructible;
using Content.Shared._Sunrise.TileAttacks;
using Content.Shared.Atmos.Components;
using Content.Shared.Camera;
using Content.Shared.Damage.Systems;
using Content.Shared.Effects;
using Content.Shared.Mech.Components;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Stunnable;
using Content.Shared.Throwing;
using Content.Shared.Whitelist;
using Robust.Server.Player;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics.Components;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._Sunrise.TileAttacks;

/// <summary>
/// Проводит атаки по тайлам: показывает предупреждения и бьёт тех, кто не ушёл.
/// </summary>
public sealed partial class TileAttackSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private DamageableSystem _damageable = default!;
    [Dependency] private DestructibleSystem _destructible = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private EntityWhitelistSystem _whitelist = default!;
    [Dependency] private FlammableSystem _flammable = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedCameraRecoilSystem _recoil = default!;
    [Dependency] private SharedColorFlashEffectSystem _colorFlash = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedStunSystem _stun = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private ThrowingSystem _throwing = default!;

    [Dependency] private EntityQuery<PhysicsComponent> _physicsQuery = default!;

    // Эффекты более крупных атак клиенты рисуют сами по одному событию.
    private const int MaxServerEffects = 40;

    // Толчок камеры в центре удара, к краю радиуса сходит на нет.
    private const float CameraKick = 1f;

    private readonly List<Entity<ActiveTileAttackComponent>> _attacks = new();
    private readonly HashSet<Entity<MobStateComponent>> _mobs = new();
    private readonly List<EntityUid> _victims = new();
    private readonly List<EntityUid> _anchored = new();

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<TileAttackActionEvent>(OnAction);
    }

    private void OnAction(TileAttackActionEvent args)
    {
        if (args.Handled)
            return;

        var origin = args.AtTarget ? args.Target : Transform(args.Performer).Coordinates;
        args.Handled = TryStartAimed(args.Performer, origin, args.Target, args.Attack);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        // Попадание может запустить новую атаку, а добавлять компонент во время перебора нельзя.
        _attacks.Clear();
        var query = EntityQueryEnumerator<ActiveTileAttackComponent>();
        while (query.MoveNext(out var uid, out var comp))
        {
            _attacks.Add((uid, comp));
        }

        foreach (var ent in _attacks)
        {
            if (!TerminatingOrDeleted(ent))
                UpdateAttack(ent);
        }
    }

    /// <summary>
    /// Начинает атаку с центром на тайле под точкой.
    /// </summary>
    /// <param name="caster">Кто атакует.</param>
    /// <param name="origin">Центр атаки. Тайлы считаются по сетке под ним.</param>
    /// <param name="target">Цель, по направлению на неё разворачиваются линии.</param>
    /// <param name="attack">Прототип атаки.</param>
    /// <param name="rage">Ярость атакующего от 0 до 1.</param>
    /// <param name="extraTargets">Сколько у атакующего противников сверх первого.</param>
    /// <returns>Началась ли атака. Без сетки под центром бить нечего.</returns>
    public bool TryStart(
        EntityUid caster,
        EntityCoordinates origin,
        EntityUid? target,
        ProtoId<TileAttackPrototype> attack,
        float rage = 0f,
        int extraTargets = 0)
    {
        EntityCoordinates? aim = null;
        if (target is { } uid && !TerminatingOrDeleted(uid))
            aim = Transform(uid).Coordinates;

        return TryStartAimed(caster, origin, aim, attack, rage, extraTargets);
    }

    /// <summary>
    /// То же, что <see cref="TryStart"/>, но линии разворачиваются по направлению на точку, а не на цель.
    /// </summary>
    public bool TryStartAimed(
        EntityUid caster,
        EntityCoordinates origin,
        EntityCoordinates? aim,
        ProtoId<TileAttackPrototype> attack,
        float rage = 0f,
        int extraTargets = 0)
    {
        if (TerminatingOrDeleted(caster) || !_transform.IsValid(origin) || !ProtoMan.Resolve(attack, out var prototype))
            return false;

        var position = _transform.ToMapCoordinates(origin);
        if (!_map.TryFindGridAt(position, out var gridUid, out var gridComp))
            return false;

        var grid = new Entity<MapGridComponent>(gridUid, gridComp);
        var centre = _map.TileIndicesFor(grid, position);
        var direction = GetDirection(caster, grid, centre, aim);
        var steps = GetSteps(grid, centre, direction, prototype.Shape, rage, extraTargets);
        if (!steps.Exists(tiles => tiles.Count > 0))
            return false;

        var place = _map.GridTileToLocal(grid, grid.Comp, centre);
        var comp = AddComp<ActiveTileAttackComponent>(SpawnAttachedTo(null, place));
        comp.StartTime = _timing.CurTime;
        comp.Attack = attack;
        comp.Caster = caster;
        comp.CasterWasDead = _mobState.IsDead(caster);
        comp.Grid = grid;
        comp.Centre = centre;
        AddSteps(comp, prototype, steps, grid.Comp.TileSize);

        if (prototype.CentreEffect is { } effect)
            SpawnAttachedTo(effect, place);

        return true;
    }

    private void UpdateAttack(Entity<ActiveTileAttackComponent> ent)
    {
        var comp = ent.Comp;
        if (TerminatingOrDeleted(comp.Grid) ||
            !TryComp<MapGridComponent>(comp.Grid, out var gridComp) ||
            !ProtoMan.Resolve(comp.Attack, out var attack))
        {
            QueueDel(ent);
            return;
        }

        var grid = new Entity<MapGridComponent>(comp.Grid, gridComp);
        var elapsed = _timing.CurTime - comp.StartTime;

        // Показанные предупреждения бьют и без атакующего, остальных шагов уже не будет.
        if (comp.Shown < comp.Steps.Count && IsCasterGone(comp))
            comp.Steps.RemoveRange(comp.Shown, comp.Steps.Count - comp.Shown);

        while (comp.Shown < comp.Steps.Count && elapsed >= comp.Steps[comp.Shown].Offset)
        {
            ShowStep(comp, grid, attack, comp.Steps[comp.Shown++]);
        }

        while (comp.Landed < comp.Shown && elapsed >= comp.Steps[comp.Landed].Offset + attack.Windup)
        {
            LandStep(comp, grid, attack, comp.Steps[comp.Landed++]);
        }

        // Удар идёт до проверки окна: сколько бы ни длился тик, каждый шаг бьёт хотя бы раз.
        if (comp.Finished < comp.Landed)
            HitVictims(comp, grid, attack);

        var window = attack.Windup + attack.ImpactWindow;
        while (comp.Finished < comp.Landed && elapsed >= comp.Steps[comp.Finished].Offset + window)
        {
            FinishStep(grid, attack, comp.Steps[comp.Finished++]);
        }

        if (comp.Finished >= comp.Steps.Count)
            QueueDel(ent);
    }

    private bool IsCasterGone(ActiveTileAttackComponent comp)
    {
        return !comp.CasterWasDead && (TerminatingOrDeleted(comp.Caster) || _mobState.IsDead(comp.Caster));
    }

    private void ShowStep(
        ActiveTileAttackComponent comp,
        Entity<MapGridComponent> grid,
        TileAttackPrototype attack,
        TileAttackStep step)
    {
        SpawnEffects(comp, grid, attack.TileEffect, step.Tiles);
        _audio.PlayPvs(attack.WarningSound, GetCentre(comp, grid));
    }

    private void LandStep(
        ActiveTileAttackComponent comp,
        Entity<MapGridComponent> grid,
        TileAttackPrototype attack,
        TileAttackStep step)
    {
        if (attack.Destroys != null)
            DestroyAnchored(grid, attack.Destroys, step.Tiles);

        SpawnEffects(comp, grid, attack.ImpactEffect, step.Tiles);

        var centre = GetCentre(comp, grid);
        _audio.PlayPvs(attack.ImpactSound, centre);
        KickCameras(centre, attack.CameraKickRange);
    }

    private void FinishStep(Entity<MapGridComponent> grid, TileAttackPrototype attack, TileAttackStep step)
    {
        // Только после удара, иначе выводок получил бы урон от породившей его атаки.
        if (attack.Residue is { } residue)
            SpawnOnTiles(grid, residue, step.Tiles);
    }

    private void HitVictims(ActiveTileAttackComponent comp, Entity<MapGridComponent> grid, TileAttackPrototype attack)
    {
        var bounds = comp.Steps[comp.Finished].Bounds;
        for (var i = comp.Finished + 1; i < comp.Landed; i++)
        {
            bounds = bounds.Union(comp.Steps[i].Bounds);
        }

        // Мировой прямоугольник накрывает и другие сетки: севший шаттл не укрытие.
        var mapId = Transform(grid).MapID;
        var worldBounds = _transform.GetWorldMatrix(grid).TransformBox(bounds);

        _victims.Clear();
        _mobs.Clear();
        _lookup.GetEntitiesIntersecting(mapId, worldBounds, _mobs, LookupFlags.Uncontained);
        foreach (var mob in _mobs)
        {
            if (!_mobState.IsDead(mob, mob.Comp))
                _victims.Add(mob);
        }

        List<EntityUid>? hurt = null;
        foreach (var victim in _victims)
        {
            if (!CanHit(comp, grid, attack, victim, out var step))
                continue;

            if (comp.Hits.Add((victim, attack.OncePerAttack ? -1 : step)) && Hit(comp, grid, attack, victim))
                (hurt ??= new()).Add(victim);
        }

        if (hurt != null)
            _colorFlash.RaiseEffect(Color.Red, hurt, Filter.Pvs(GetCentre(comp, grid), entityMan: EntityManager));
    }

    private bool CanHit(
        ActiveTileAttackComponent comp,
        Entity<MapGridComponent> grid,
        TileAttackPrototype attack,
        EntityUid victim,
        out int step)
    {
        step = 0;

        // Предыдущее попадание могло удалить и эту жертву.
        if (victim == comp.Caster || TerminatingOrDeleted(victim))
            return false;

        // Решает центр тела: края в SS14 почти всегда задевают соседний тайл.
        var tile = _map.WorldToTile(grid, grid.Comp, _transform.GetWorldPosition(victim));
        return comp.TileSteps.TryGetValue(tile, out step) &&
               step >= comp.Finished &&
               step < comp.Landed &&
               !_whitelist.IsWhitelistPass(attack.Blacklist, victim);
    }

    /// <returns>Получила ли жертва урон и цела ли она.</returns>
    private bool Hit(
        ActiveTileAttackComponent comp,
        Entity<MapGridComponent> grid,
        TileAttackPrototype attack,
        EntityUid victim)
    {
        EntityUid? origin = TerminatingOrDeleted(comp.Caster) ? null : comp.Caster;
        var multiplier = _mobState.IsCritical(victim) ? attack.CriticalMultiplier : 1f;

        var dealt = _damageable.ChangeDamage(
            victim,
            attack.Damage * multiplier,
            origin: origin,
            armorPenetration: attack.ArmorPenetration);

        if (TerminatingOrDeleted(victim))
            return false;

        if (attack.FireStacks > 0f && TryComp<FlammableComponent>(victim, out var flammable))
            _flammable.AdjustFireStacks(victim, attack.FireStacks * multiplier, flammable, ignite: true);

        // Мехи и лежащие в крите остаются на месте.
        if (_mobState.IsAlive(victim) && !HasComp<MechComponent>(victim))
        {
            if (attack.Knockdown > TimeSpan.Zero)
                _stun.TryKnockdown(victim, attack.Knockdown, drop: false);

            if (attack.ThrowDistance > 0f)
                Throw(comp, grid, victim, attack.ThrowDistance, origin);
        }

        return dealt.AnyPositive();
    }

    private void Throw(
        ActiveTileAttackComponent comp,
        Entity<MapGridComponent> grid,
        EntityUid victim,
        float distance,
        EntityUid? user)
    {
        var direction = _transform.GetWorldPosition(victim) - _map.GridTileToWorldPos(grid, grid.Comp, comp.Centre);
        direction = direction == Vector2.Zero ? _random.NextAngle().ToVec() : direction.Normalized();
        _throwing.TryThrow(victim, direction * distance, user: user, pushbackRatio: 0f, recoil: false);
    }

    private void DestroyAnchored(Entity<MapGridComponent> grid, EntityWhitelist destroys, List<Vector2i> tiles)
    {
        foreach (var tile in tiles)
        {
            _anchored.Clear();
            _map.GetAnchoredEntities(grid, tile, _anchored);

            foreach (var uid in _anchored)
            {
                // Две атаки в один тик не должны выбить руду из одной породы дважды.
                if (!EntityManager.IsQueuedForDeletion(uid) && _whitelist.IsWhitelistPass(destroys, uid))
                    _destructible.DestroyEntity(uid);
            }
        }
    }

    private void KickCameras(EntityCoordinates centre, float range)
    {
        if (range <= 0f)
            return;

        var epicentre = _transform.ToMapCoordinates(centre);
        foreach (var session in Filter.Empty().AddInRange(epicentre, range, _player, EntityManager).Recipients)
        {
            if (session.AttachedEntity is not { } uid)
                continue;

            var delta = _transform.GetWorldPosition(uid) - epicentre.Position;
            var distance = delta.Length();
            var direction = distance > 0f ? delta / distance : Vector2.UnitX;
            _recoil.KickCamera(uid, direction * CameraKick * Math.Max(1f - distance / range, 0f));
        }
    }

    private void SpawnEffects(
        ActiveTileAttackComponent comp,
        Entity<MapGridComponent> grid,
        EntProtoId? effect,
        List<Vector2i> tiles)
    {
        if (effect is not { } prototype)
            return;

        if (comp.TileSteps.Count <= MaxServerEffects)
        {
            SpawnOnTiles(grid, prototype, tiles);
            return;
        }

        var filter = Filter.Pvs(GetCentre(comp, grid), entityMan: EntityManager);
        RaiseNetworkEvent(new TileAttackEffectsEvent(GetNetEntity(grid), prototype, tiles), filter);
    }

    private void SpawnOnTiles(Entity<MapGridComponent> grid, EntProtoId prototype, List<Vector2i> tiles)
    {
        foreach (var tile in tiles)
        {
            SpawnAttachedTo(prototype, _map.GridTileToLocal(grid, grid.Comp, tile));
        }
    }

    private EntityCoordinates GetCentre(ActiveTileAttackComponent comp, Entity<MapGridComponent> grid)
    {
        return _map.GridTileToLocal(grid, grid.Comp, comp.Centre);
    }
}
