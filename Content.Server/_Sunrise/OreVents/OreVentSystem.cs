using Content.Server._Sunrise.Helpers;
using Content.Server._Sunrise.MapAnnouncements;
using Content.Server._Sunrise.MapMarkers;
using Content.Server._Sunrise.Planets;
using Content.Server._Sunrise.Salvage;
using Content.Server._Sunrise.WaveDefense;
using Content.Server.Power.EntitySystems;
using Content.Server.Stack;
using Content.Shared._Sunrise.OreVents;
using Content.Shared.Damage.Systems;
using Content.Shared.DoAfter;
using Content.Shared.Examine;
using Content.Shared.Interaction;
using Content.Shared.Item;
using Content.Shared.Mining.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Content.Shared.Storage.EntitySystems;
using Content.Shared.Vehicle.Systems;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Containers;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._Sunrise.OreVents;

/// <summary>
/// Рудные жилы: обследование, бурение под атакой местных и добыча после него.
/// </summary>
public sealed partial class OreVentSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private DamageableSystem _damageable = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private MapAnnouncementSystem _announcements = default!;
    [Dependency] private MapMarkerSystem _markers = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private MobThresholdSystem _threshold = default!;
    [Dependency] private PlanetSystem _planet = default!;
    [Dependency] private PowerReceiverSystem _power = default!;
    [Dependency] private SalvageTicketRewardSystem _tickets = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedPhysicsSystem _physics = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedStorageSystem _storage = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private StackSystem _stack = default!;
    [Dependency] private SurroundingsSystem _surroundings = default!;
    [Dependency] private VehicleSystem _vehicle = default!;
    [Dependency] private WaveDefenseSystem _waveDefense = default!;

    [Dependency] private EntityQuery<ItemComponent> _itemQuery = default!;
    [Dependency] private EntityQuery<MapGridComponent> _gridQuery = default!;
    [Dependency] private EntityQuery<OreVentComponent> _ventQuery = default!;
    [Dependency] private EntityQuery<OreVentRigComponent> _rigQuery = default!;

    private const float MinBoxDistance = 1f;
    private const float MaxBoxDistance = 1.5f;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<PlanetGeneratedEvent>(OnPlanetGenerated);
        SubscribeLocalEvent<OreVentComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<OreVentComponent, ExaminedEvent>(OnExamined);
        SubscribeLocalEvent<OreVentComponent, InteractUsingEvent>(OnInteractUsing);
        SubscribeLocalEvent<OreVentComponent, OreVentSurveyDoAfterEvent>(OnSurveyed);
        SubscribeLocalEvent<OreVentComponent, OreVentDrillDoAfterEvent>(OnDrillReady);

        InitializeRigs();
    }

    private void OnPlanetGenerated(ref PlanetGeneratedEvent args)
    {
        // Чтобы первая вылазка не шла вслепую, ближайшую из жил, которые вскрывает дрон, станция знает сразу.
        Entity<OreVentComponent>? nearest = null;
        var nearestDistance = float.MaxValue;

        // Планета готовится ещё до раунда, когда карта стоит на паузе.
        var query = AllEntityQuery<OreVentComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var vent, out var xform))
        {
            if (vent.Drone == null || xform.MapUid != args.Planet.Owner)
                continue;

            var distance = _planet.GetStationDistance(args.Planet, _transform.GetWorldPosition(xform));
            if (distance >= nearestDistance)
                continue;

            nearest = (uid, vent);
            nearestDistance = distance;
        }

        if (nearest is { } found)
            Discover(found);
    }

    private void OnMapInit(Entity<OreVentComponent> ent, ref MapInitEvent args)
    {
        DealOres(ent);
    }

    private void OnExamined(Entity<OreVentComponent> ent, ref ExaminedEvent args)
    {
        if (ent.Comp.State == OreVentState.Hidden)
        {
            args.PushMarkup(Loc.GetString("sunrise-ore-vents-examine-hidden"));
            return;
        }

        using (args.PushGroup(nameof(OreVentComponent)))
        {
            args.PushMarkup(Loc.GetString("sunrise-ore-vents-examine-ores", ("ores", GetOreNames(ent))));
            args.PushMarkup(Loc.GetString(ent.Comp.State switch
            {
                OreVentState.Defending => "sunrise-ore-vents-examine-defending",
                OreVentState.Tapped => "sunrise-ore-vents-examine-tapped",
                _ when ent.Comp.Drone == null => "sunrise-ore-vents-examine-needs-rig",
                _ => "sunrise-ore-vents-examine-needs-scanner",
            }));
        }
    }

    private void OnInteractUsing(Entity<OreVentComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled || !HasComp<MiningScannerComponent>(args.Used))
            return;

        args.Handled = true;
        TryWork(ent, null, args.User, args.Used);
    }

    private void OnSurveyed(Entity<OreVentComponent> ent, ref OreVentSurveyDoAfterEvent args)
    {
        // Пока один возился, жилу мог обследовать кто-то другой.
        if (args.Cancelled || args.Handled || ent.Comp.State != OreVentState.Hidden)
            return;

        args.Handled = true;
        Discover(ent);

        _audio.PlayPvs(ent.Comp.DiscoverSound, ent);
        Tell(Loc.GetString("sunrise-ore-vents-discovered"), ent, args.User);
        _tickets.Give(_vehicle.GetOperatorOrSelf(args.User), ent.Comp.DiscoveryTickets);
    }

    private void OnDrillReady(Entity<OreVentComponent> ent, ref OreVentDrillDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled)
            return;

        args.Handled = true;

        Entity<OreVentRigComponent>? rig = null;
        if (args.Target is { } target && _rigQuery.TryComp(target, out var rigComp))
            rig = (target, rigComp);

        // Пока шла подготовка, всё могло измениться.
        if (GetObstacle(ent, rig) is { } obstacle)
            Tell(obstacle, ent, args.User);
        else if (rig is { } installed)
            StartDefense(ent, installed);
        else if (ent.Comp.Drone is { } drone)
            StartDefense(ent, Spawn(drone, Transform(ent).Coordinates));
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var vents = EntityQueryEnumerator<OreVentComponent>();
        while (vents.MoveNext(out var uid, out var vent))
        {
            if (vent.State != OreVentState.Tapped || _timing.CurTime < vent.NextOutput)
                continue;

            vent.NextOutput = _timing.CurTime + vent.OutputInterval;
            ProduceOre((uid, vent));
        }

        UpdateRigs();
    }

    /// <summary>
    /// Обследует жилу, а уже обследованную готовит к бурению.
    /// </summary>
    private void TryWork(
        Entity<OreVentComponent> vent,
        Entity<OreVentRigComponent>? rig,
        EntityUid user,
        EntityUid? used = null)
    {
        if (GetObstacle(vent, rig) is { } obstacle)
        {
            Tell(obstacle, vent, user);
            return;
        }

        DoAfterEvent ev = vent.Comp.State == OreVentState.Hidden
            ? new OreVentSurveyDoAfterEvent()
            : new OreVentDrillDoAfterEvent();

        _doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager,
            user,
            vent.Comp.WorkTime,
            ev,
            vent,
            rig?.Owner ?? vent.Owner,
            used)
        {
            BreakOnMove = true,
            BreakOnDamage = true,
            // Буровую запускают и из меха, у которого рук нет.
            NeedHand = used != null,
        });
    }

    /// <summary>
    /// Объясняет игроку, почему с жилой сейчас ничего не сделать. Если всё в порядке, возвращает null.
    /// </summary>
    private string? GetObstacle(Entity<OreVentComponent> vent, Entity<OreVentRigComponent>? rig)
    {
        if (vent.Comp.State == OreVentState.Defending)
            return Loc.GetString("sunrise-ore-vents-busy");

        if (vent.Comp.State == OreVentState.Tapped)
            return Loc.GetString("sunrise-ore-vents-already-tapped");

        if (rig is { } installed && GetRigObstacle(installed, vent) is { } broken)
            return broken;

        if (vent.Comp.State == OreVentState.Hidden)
            return null;

        var wait = vent.Comp.NextAttempt - _timing.CurTime;
        if (wait > TimeSpan.Zero)
            return Loc.GetString("sunrise-ore-vents-cooldown", ("seconds", (int) Math.Ceiling(wait.TotalSeconds)));

        if (rig == null && vent.Comp.Drone == null)
            return Loc.GetString("sunrise-ore-vents-needs-rig");

        return null;
    }

    private void Discover(Entity<OreVentComponent> ent)
    {
        SetState(ent, OreVentState.Discovered);
        Mark(ent, ent.Comp.DiscoveredColor);
    }

    private void StartDefense(Entity<OreVentComponent> vent, EntityUid rig)
    {
        if (!_waveDefense.TryStart(rig, vent.Comp.Defense))
            return;

        var rigComp = EnsureComp<OreVentRigComponent>(rig);
        rigComp.Vent = vent;
        UpdateRigVisuals((rig, rigComp));
        if (rigComp.StartEffect is { } effect)
            Spawn(effect, Transform(rig).Coordinates);

        SetState(vent, OreVentState.Defending);
        _audio.PlayPvs(vent.Comp.StartSound, vent);
        Announce(vent, vent.Comp.StartMessage);
    }

    /// <summary>
    /// Открывает удержанную жилу: теперь она до конца раунда выдаёт руду.
    /// </summary>
    private void Tap(Entity<OreVentComponent> ent, List<EntityUid> defenders)
    {
        SetState(ent, OreVentState.Tapped);
        ent.Comp.NextOutput = _timing.CurTime + ent.Comp.OutputInterval;

        // Вместо машины остаётся насос, сквозь него уже не пройти.
        _physics.SetCanCollide(ent, true);

        _surroundings.TryFindFreeSpot(Transform(ent).Coordinates, MinBoxDistance, MaxBoxDistance, out var spot);
        Spawn(ent.Comp.Box, spot);

        Mark(ent, ent.Comp.TappedColor);
        _audio.PlayPvs(ent.Comp.TappedSound, ent);
        Announce(ent, ent.Comp.TappedMessage);

        foreach (var defender in defenders)
        {
            _tickets.Give(defender, ent.Comp.DefenseTickets);
        }

        var ev = new OreVentTappedEvent(ent, defenders);
        RaiseLocalEvent(ent, ref ev, true);
    }

    /// <summary>
    /// Закрывает жилу после потери машины. Через некоторое время можно попробовать ещё раз.
    /// </summary>
    private void Close(Entity<OreVentComponent> ent)
    {
        SetState(ent, OreVentState.Discovered);
        ent.Comp.NextAttempt = _timing.CurTime + ent.Comp.RetryCooldown;
    }

    private void SetState(Entity<OreVentComponent> ent, OreVentState state)
    {
        ent.Comp.State = state;
        _appearance.SetData(ent, OreVentVisuals.State, state);
    }

    private void Mark(EntityUid vent, Color color)
    {
        _markers.SetMarker(vent, Loc.GetString("sunrise-ore-vents-marker", ("vent", Name(vent))), color);
    }

    /// <summary>
    /// Показывает сообщение тому, кто работает с жилой. Если это мех, сообщение получит пилот.
    /// </summary>
    private void Tell(string message, EntityUid source, EntityUid user)
    {
        _popup.PopupEntity(message, source, _vehicle.GetOperatorOrSelf(user));
    }

    private void Announce(EntityUid vent, LocId? message)
    {
        if (message is { } text)
            _announcements.Announce(Transform(vent).MapID, Loc.GetString(text, ("vent", Name(vent))));
    }
}

/// <summary>
/// Рудную жилу удержали, и она начала выдавать руду. Приходит на саму жилу и всем остальным.
/// </summary>
/// <param name="Defenders">Живые игроки, которые отбивали машину или чинили её и остались рядом.</param>
[ByRefEvent]
public readonly record struct OreVentTappedEvent(EntityUid Vent, List<EntityUid> Defenders);
