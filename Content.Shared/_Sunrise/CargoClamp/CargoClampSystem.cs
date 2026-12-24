using Content.Shared.DoAfter;
using Content.Shared.Examine;
using Content.Shared.Hands;
using Content.Shared.Interaction;
using Content.Shared.Maps;
using Content.Shared.Mobs.Components;
using Content.Shared.Physics;
using Content.Shared.Popups;
using Content.Shared.Whitelist;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Timing;

namespace Content.Shared._Sunrise.CargoClamp;

/// <summary>
/// Поднимает ящики захватом в руке и расставляет их по местам.
/// </summary>
public sealed partial class CargoClampSystem : EntitySystem
{
    [Dependency] private EntityWhitelistSystem _whitelist = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private TurfSystem _turf = default!;

    [Dependency] private EntityQuery<ContainerManagerComponent> _containerQuery;
    [Dependency] private EntityQuery<MobStateComponent> _mobQuery;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<CargoClampComponent, ComponentInit>(OnInit);
        SubscribeLocalEvent<CargoClampComponent, AfterInteractEvent>(OnAfterInteract);
        SubscribeLocalEvent<CargoClampComponent, CargoClampGrabDoAfterEvent>(OnGrabDoAfter);
        SubscribeLocalEvent<CargoClampComponent, CargoClampPlaceDoAfterEvent>(OnPlaceDoAfter);
        SubscribeLocalEvent<CargoClampComponent, GotUnequippedHandEvent>(OnUnequippedHand);
        SubscribeLocalEvent<CargoClampComponent, ExaminedEvent>(OnExamined);
    }

    private void OnInit(Entity<CargoClampComponent> ent, ref ComponentInit args)
    {
        ent.Comp.Container = _container.EnsureContainer<Container>(ent.Owner, CargoClampComponent.ContainerId);
    }

    private void OnAfterInteract(Entity<CargoClampComponent> ent, ref AfterInteractEvent args)
    {
        if (args.Handled || !args.CanReach)
            return;

        if (args.Target is { } target && _whitelist.IsValid(ent.Comp.Whitelist, target))
            args.Handled = TryStartGrab(ent, target, args.User);
        else if (ent.Comp.Container.Count > 0)
            args.Handled = TryStartPlace(ent, args.ClickLocation, args.User);
    }

    private void OnGrabDoAfter(Entity<CargoClampComponent> ent, ref CargoClampGrabDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled || args.Target is not { } target || !CanGrab(ent, target, args.User))
            return;

        args.Handled = _container.Insert(target, ent.Comp.Container);
        if (args.Handled)
            _audio.PlayPredicted(ent.Comp.Sound, ent, args.User);
    }

    private void OnPlaceDoAfter(Entity<CargoClampComponent> ent, ref CargoClampPlaceDoAfterEvent args)
    {
        var location = GetCoordinates(args.Location);

        if (args.Cancelled || args.Handled || !CanPlace(ent, location, args.User))
            return;

        args.Handled = _container.Remove(ent.Comp.Container.ContainedEntities[^1], ent.Comp.Container, destination: location, localRotation: Angle.Zero);
        if (args.Handled)
            _audio.PlayPredicted(ent.Comp.Sound, ent, args.User);
    }

    private void OnUnequippedHand(Entity<CargoClampComponent> ent, ref GotUnequippedHandEvent args)
    {
        // Без оператора захват разжимается и роняет всё, что держал.
        if (!_timing.ApplyingState)
            _container.EmptyContainer(ent.Comp.Container, destination: _transform.GetMoverCoordinates(args.User));
    }

    private void OnExamined(Entity<CargoClampComponent> ent, ref ExaminedEvent args)
    {
        if (args.IsInDetailsRange)
            args.PushMarkup(Loc.GetString("cargo-clamp-examine", ("count", ent.Comp.Container.Count), ("max", ent.Comp.Capacity)));
    }

    private bool TryStartGrab(Entity<CargoClampComponent> ent, EntityUid target, EntityUid user)
    {
        return CanGrab(ent, target, user)
               && StartDoAfter(ent, user, new CargoClampGrabDoAfterEvent(), target);
    }

    private bool CanGrab(Entity<CargoClampComponent> ent, EntityUid target, EntityUid user, bool quiet = false)
    {
        string? problem = null;

        if (ent.Comp.Container.Count >= ent.Comp.Capacity)
            problem = "cargo-clamp-full";
        else if (Transform(target).Anchored)
            problem = "cargo-clamp-anchored";
        else if (ContainsCreature(target))
            problem = "cargo-clamp-creature-inside";

        if (problem == null)
            return true;

        if (!quiet)
            _popup.PopupEntity(Loc.GetString(problem), target, user);

        return false;
    }

    private bool TryStartPlace(Entity<CargoClampComponent> ent, EntityCoordinates location, EntityUid user)
    {
        return CanPlace(ent, location, user)
               && StartDoAfter(ent, user, new CargoClampPlaceDoAfterEvent(GetNetCoordinates(location)));
    }

    private bool CanPlace(Entity<CargoClampComponent> ent, EntityCoordinates location, EntityUid user, bool quiet = false)
    {
        if (ent.Comp.Container.Count == 0)
            return false;

        if (_turf.TryGetTileRef(location, out var tile) && !_turf.IsTileBlocked(tile.Value, CollisionGroup.CrateMask))
            return true;

        if (!quiet)
            _popup.PopupEntity(Loc.GetString("cargo-clamp-no-space"), user, user);

        return false;
    }

    private bool StartDoAfter(Entity<CargoClampComponent> ent, EntityUid user, DoAfterEvent ev, EntityUid? target = null)
    {
        var args = new DoAfterArgs(EntityManager, user, ent.Comp.Delay, ev, ent, target: target, used: ent)
        {
            BreakOnMove = true,
            BreakOnDamage = true,
            NeedHand = true,
        };

        if (!_doAfter.TryStartDoAfter(args))
            return false;

        _audio.PlayPredicted(ent.Comp.Sound, ent, user);
        return true;
    }

    /// <summary>
    /// Есть ли внутри, на любой глубине, существо. Иначе захват прятал бы игроков.
    /// </summary>
    private bool ContainsCreature(EntityUid uid)
    {
        if (!_containerQuery.TryComp(uid, out var manager))
            return false;

        foreach (var container in _container.GetAllContainers(uid, manager))
        {
            foreach (var contained in container.ContainedEntities)
            {
                if (_mobQuery.HasComp(contained) || ContainsCreature(contained))
                    return true;
            }
        }

        return false;
    }
}
