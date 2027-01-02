using Content.Server.GameTicking.Rules;
using Content.Shared._Sunrise.DmArena;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.EnergyDome;
using Content.Shared.Fluids.Components;
using Content.Shared.Interaction.Events;
using Content.Shared.Item;
using Content.Shared.Mobs.Components;
using Content.Shared.Movement.Components;
using Content.Shared.Movement.Pulling.Events;
using Content.Shared.Physics;
using Content.Shared.Tag;
using Content.Shared.Tools.Components;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Prototypes;
using Robust.Shared.Spawners;

namespace Content.Server._Sunrise.DmArena;

public sealed partial class DmArenaSystem
{
    // Эта часть: подготовка карты, защита объектов и уборка предметов

    [Dependency] private SharedPhysicsSystem _physics = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedPointLightSystem _light = default!;
    [Dependency] private TagSystem _tags = default!;

    [Dependency] private EntityQuery<DamageableComponent> _damageableQuery = default!;
    [Dependency] private EntityQuery<DmArenaMapItemComponent> _mapItemQuery = default!;
    [Dependency] private EntityQuery<ItemComponent> _itemQuery = default!;
    [Dependency] private EntityQuery<MapGridComponent> _gridQuery = default!;
    [Dependency] private EntityQuery<MobStateComponent> _mobStateQuery = default!;
    [Dependency] private EntityQuery<PuddleComponent> _puddleQuery = default!;
    [Dependency] private EntityQuery<TransformComponent> _xformQuery = default!;

    private static readonly ProtoId<TagPrototype> CatwalkTag = "Catwalk";
    private static readonly EntProtoId FloorLight = "AlwaysPoweredFloorLight";
    private static readonly EntProtoId FloorWater = "FloorWaterEntity";

    private readonly Stack<EntityUid> _walkStack = new();
    private readonly List<EntityUid> _waterBuffer = new();

    [SubscribeLocalEvent]
    private void OnGridsLoaded(Entity<DmArenaRuleComponent> ent, ref RuleLoadedGridsEvent args)
    {
        ent.Comp.ArenaMap = args.Map;
        ent.Comp.ArenaGrids.UnionWith(args.Grids);
        PrepareMap(args.Map, ent.Comp.LightMultiplier);
    }

    private void PrepareMap(MapId map, float lightMultiplier)
    {
        if (!_map.TryGetMap(map, out var mapUid))
            return;

        // Снимок карты сохранён на паузе
        _map.SetPaused(mapUid.Value, false);
        _walkStack.Push(mapUid.Value);

        while (_walkStack.TryPop(out var uid))
        {
            if (!_xformQuery.TryComp(uid, out var xform))
                continue;

            var children = xform.ChildEnumerator;
            while (children.MoveNext(out var child))
            {
                _walkStack.Push(child);
            }

            if (_damageableQuery.HasComp(uid))
                ShieldEntity(uid);

            if (_itemQuery.HasComp(uid) || _puddleQuery.HasComp(uid))
                EnsureComp<DmArenaMapItemComponent>(uid);

            if (_light.TryGetLight(uid, out var light))
                _light.SetEnergy(uid, light.Energy * lightMultiplier, light);

            PrepareFloor(uid, xform);
        }

        foreach (var uid in _waterBuffer)
        {
            RemComp<SpeedModifierContactsComponent>(uid);
        }

        _waterBuffer.Clear();
    }

    private void PrepareFloor(EntityUid uid, TransformComponent xform)
    {
        var prototype = MetaData(uid).EntityPrototype?.ID;

        // Напольные лампы не должны ловить пули
        if (prototype == FloorLight.Id && TryComp<FixturesComponent>(uid, out var fixtures))
        {
            foreach (var (id, fixture) in fixtures.Fixtures)
            {
                var layer = fixture.CollisionLayer & ~(int) CollisionGroup.BulletImpassable;
                _physics.SetCollisionLayer(uid, id, fixture, layer, fixtures);
            }
        }

        if (prototype != FloorWater.Id
            || xform.GridUid is not { } grid
            || !_gridQuery.TryComp(grid, out var gridComp))
            return;

        foreach (var anchored in _map.GetAnchoredEntities((grid, gridComp), xform.Coordinates))
        {
            if (!_tags.HasTag(anchored, CatwalkTag))
                continue;

            _waterBuffer.Add(uid);
            break;
        }
    }

    [SubscribeLocalEvent]
    private void OnDamageableStartup(Entity<DamageableComponent> ent, ref ComponentStartup args)
    {
        if (CurrentRule?.ArenaMap is { } map && Transform(ent).MapID == map)
            ShieldEntity(ent);
    }

    private void ShieldEntity(EntityUid uid)
    {
        if (!_mobStateQuery.HasComp(uid) && !HasComp<EnergyDomeComponent>(uid))
            EnsureComp<DmArenaShieldedComponent>(uid);
    }

    [SubscribeLocalEvent]
    private void OnArenaEntityDamage(Entity<DmArenaShieldedComponent> ent, ref BeforeDamageChangedEvent args)
    {
        args.Cancelled = true;
    }

    // Событие приходит и инструменту, и цели: сами инструменты не блокируем
    [SubscribeLocalEvent]
    private void OnArenaEntityToolUse(Entity<DmArenaShieldedComponent> ent, ref ToolUseAttemptEvent args)
    {
        if (HasComp<ToolComponent>(ent))
            return;

        _popup.PopupEntity(Loc.GetString("dm-arena-indestructible"), ent, args.User);
        args.Cancel();
    }

    [SubscribeLocalEvent]
    private void OnFighterToolUse(Entity<DmArenaFighterComponent> ent, ref ToolUserAttemptUseEvent args)
    {
        if (args.Target is not { } target || !HasComp<ToolTileCompatibleComponent>(target))
            return;

        _popup.PopupEntity(Loc.GetString("dm-arena-indestructible"), ent, ent);
        args.Cancelled = true;
    }

    [SubscribeLocalEvent]
    private void OnMapItemPickup(Entity<DmArenaMapItemComponent> ent, ref GettingPickedUpAttemptEvent args)
    {
        args.Cancel();
    }

    [SubscribeLocalEvent]
    private void OnMapItemInteract(Entity<DmArenaMapItemComponent> ent, ref GettingInteractedWithAttemptEvent args)
    {
        args.Cancelled = true;
    }

    [SubscribeLocalEvent]
    private void OnMapItemPull(Entity<DmArenaMapItemComponent> ent, ref PullAttemptEvent args)
    {
        args.Cancelled = true;
    }

    private void SweepLooseItems(DmArenaRuleComponent rule)
    {
        if (rule.Players.Count == 0 && !rule.NeedsSweep)
            return;

        foreach (var grid in rule.ArenaGrids)
        {
            SweepChildren(grid, rule.SweepDespawnTime);
        }

        if (_map.TryGetMap(rule.ArenaMap, out var mapUid))
            SweepChildren(mapUid.Value, rule.SweepDespawnTime);

        if (rule.Players.Count == 0)
            rule.NeedsSweep = false;
    }

    private void SweepChildren(EntityUid parent, float despawnTime)
    {
        var children = Transform(parent).ChildEnumerator;
        while (children.MoveNext(out var uid))
        {
            var loose = _itemQuery.HasComp(uid) && !_mobStateQuery.HasComp(uid) || _puddleQuery.HasComp(uid);

            if (!loose || _mapItemQuery.HasComp(uid) || HasComp<TimedDespawnComponent>(uid))
                continue;

            EnsureComp<DmArenaSweptComponent>(uid);
            EnsureComp<TimedDespawnComponent>(uid).Lifetime = despawnTime;
        }
    }

    // Поднятое бойцом, в том числе в рюкзак, не должно исчезнуть
    [SubscribeLocalEvent]
    private void OnSweptPickedUp(Entity<DmArenaSweptComponent> ent, ref EntGotInsertedIntoContainerMessage args)
    {
        var owner = args.Container.Owner;

        while (!_fighterQuery.HasComp(owner))
        {
            if (!_container.TryGetContainingContainer((owner, null, null), out var outer))
                return;

            owner = outer.Owner;
        }

        CancelDespawn(ent);
    }

    private void CancelDespawn(EntityUid uid)
    {
        if (RemComp<DmArenaSweptComponent>(uid))
            RemComp<TimedDespawnComponent>(uid);

        if (!TryComp<ContainerManagerComponent>(uid, out var manager))
            return;

        foreach (var container in _container.GetAllContainers(uid, manager))
        {
            foreach (var contained in container.ContainedEntities)
            {
                CancelDespawn(contained);
            }
        }
    }
}
