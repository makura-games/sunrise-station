using Content.Shared._Sunrise.ClockworkCult;
using Content.Shared._Sunrise.ClockworkCult.Components;
using Content.Shared._Sunrise.Disguise;
using Content.Shared.DoAfter;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Mind;
using Content.Shared.Popups;
using Content.Shared.Tools;
using Content.Shared.Tools.Systems;
using Robust.Server.Audio;
using Robust.Shared.Audio;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._Sunrise.ClockworkCult.Mobs;

public sealed partial class CogscarabSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private AudioSystem _audio = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedToolSystem _tool = default!;
    [Dependency] private SharedMindSystem _mind = default!;
    [Dependency] private DisguiseSystem _disguise = default!;
    [Dependency] private SharedHandsSystem _hands = default!;

    [Dependency] private EntityQuery<ClockworkCultistComponent> _cultistQuery = default!;
    [Dependency] private EntityQuery<CogscarabComponent> _scarabQuery = default!;
    [Dependency] private EntityQuery<HeraldsBeaconComponent> _beaconQuery = default!;
    [Dependency] private EntityQuery<TransformComponent> _xformQuery = default!;

    private static readonly ProtoId<ToolQualityPrototype> AnchoringQuality = "Anchoring";
    private static readonly SoundSpecifier RatchetSound = new SoundPathSpecifier("/Audio/Items/ratchet.ogg");

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<CogscarabComponent, InteractHandEvent>(OnInteractHand);
        SubscribeLocalEvent<CogscarabComponent, InteractUsingEvent>(OnInteractUsing);
        SubscribeLocalEvent<CogscarabComponent, WindUpCogscarabDoAfterEvent>(OnWindUpDoAfter);
        SubscribeLocalEvent<CogscarabComponent, MapInitEvent>(OnScarabMapInit);
    }

    private void OnScarabMapInit(Entity<CogscarabComponent> ent, ref MapInitEvent args)
    {
        var coords = _xformQuery.GetComponent(ent.Owner).Coordinates;
        var omnitool = Spawn("SunriseClockworkOmnitool", coords);
        var brassmaker = Spawn("SunriseBrassmaker", coords);
        _hands.TryPickupAnyHand(ent.Owner, omnitool);
        _hands.TryPickupAnyHand(ent.Owner, brassmaker);
    }

    private void OnInteractHand(Entity<CogscarabComponent> ent, ref InteractHandEvent args)
    {
        if (args.Handled)
            return;

        if (TryStartWindUp(ent, args.User, used: null))
            args.Handled = true;
    }

    private void OnInteractUsing(Entity<CogscarabComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled)
            return;

        if (TryStartWindUp(ent, args.User, args.Used))
            args.Handled = true;
    }

    public bool TryStartWindUp(Entity<CogscarabComponent> scarab, EntityUid user, EntityUid? used)
    {
        if (!CanStartWindUp(scarab, user, used))
            return false;

        DoStartWindUp(scarab, user, used);
        return true;
    }

    public bool CanStartWindUp(Entity<CogscarabComponent> scarab, EntityUid user, EntityUid? used, bool quiet = false)
    {
        if (!_cultistQuery.HasComp(user) && !_scarabQuery.HasComp(user))
        {
            if (!quiet)
                _popup.PopupClient(Loc.GetString("clockwork-cogscarab-windup-not-cultist"), scarab.Owner, user, PopupType.SmallCaution);
            return false;
        }

        if (used != null && !_tool.HasQuality(used.Value, AnchoringQuality))
        {
            return false;
        }

        if (scarab.Comp.WindUpSeconds >= scarab.Comp.MaxWindUpSeconds)
        {
            if (!quiet)
                _popup.PopupClient(Loc.GetString("clockwork-cogscarab-already-wound"), scarab.Owner, user, PopupType.Medium);
            return false;
        }

        return true;
    }

    private void DoStartWindUp(Entity<CogscarabComponent> scarab, EntityUid user, EntityUid? used)
    {
        var doAfterArgs = new DoAfterArgs(EntityManager, user, TimeSpan.FromSeconds(3), new WindUpCogscarabDoAfterEvent(), scarab.Owner, target: scarab.Owner, used: used)
        {
            BreakOnDamage = true,
            BreakOnMove = true,
            NeedHand = true
        };

        _doAfter.TryStartDoAfter(doAfterArgs);

        _popup.PopupEntity(Loc.GetString("clockwork-cogscarab-winding-start", ("user", user), ("target", scarab.Owner)), scarab.Owner, user);
    }

    private void OnWindUpDoAfter(Entity<CogscarabComponent> ent, ref WindUpCogscarabDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled)
            return;

        args.Handled = true;

        ent.Comp.WindUpSeconds = ent.Comp.MaxWindUpSeconds;
        ent.Comp.Warned60 = false;
        ent.Comp.Warned30 = false;
        Dirty(ent.Owner, ent.Comp);

        _audio.PlayPvs(RatchetSound, ent.Owner);
        _popup.PopupEntity(Loc.GetString("clockwork-cogscarab-wound-up", ("user", args.User), ("target", ent.Owner)), ent.Owner);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var curTime = _timing.CurTime;
        var query = EntityQueryEnumerator<CogscarabComponent, TransformComponent>();

        while (query.MoveNext(out var uid, out var scarab, out var xform))
        {
            if (curTime < scarab.NextTick)
                continue;

            scarab.NextTick = curTime + TimeSpan.FromSeconds(1);

            var nearActiveBeacon = false;
            var beaconQuery = EntityQueryEnumerator<HeraldsBeaconComponent, TransformComponent>();
            while (beaconQuery.MoveNext(out var beaconUid, out var beacon, out var beaconXform))
            {
                if (!beaconXform.Anchored || _disguise.IsDisguised(beaconUid))
                    continue;

                if (beaconXform.Coordinates.InRange(EntityManager, xform.Coordinates, 7f))
                {
                    nearActiveBeacon = true;
                    break;
                }
            }

            if (nearActiveBeacon)
            {
                scarab.WindUpSeconds = scarab.MaxWindUpSeconds;
                scarab.Warned60 = false;
                scarab.Warned30 = false;
                Dirty(uid, scarab);
                continue;
            }

            scarab.WindUpSeconds -= 1f;

            if (scarab.WindUpSeconds > 60f)
            {
                scarab.Warned60 = false;
                scarab.Warned30 = false;
            }
            else if (scarab.WindUpSeconds <= 60f && scarab.WindUpSeconds > 30f && !scarab.Warned60)
            {
                scarab.Warned60 = true;
                _popup.PopupEntity(Loc.GetString("clockwork-cogscarab-windup-warning-60"), uid, uid, PopupType.MediumCaution);
            }
            else if (scarab.WindUpSeconds <= 30f && scarab.WindUpSeconds > 0f && !scarab.Warned30)
            {
                scarab.Warned30 = true;
                _popup.PopupEntity(Loc.GetString("clockwork-cogscarab-windup-warning-30"), uid, uid, PopupType.LargeCaution);
            }
            else if (scarab.WindUpSeconds <= 0f)
            {
                var coords = xform.Coordinates;
                Spawn("SunriseCogscarabShell", coords);

                _popup.PopupCoordinates(Loc.GetString("clockwork-cogscarab-shut-down"), coords, PopupType.LargeCaution);
                QueueDel(uid);
                continue;
            }

            Dirty(uid, scarab);
        }
    }
}
