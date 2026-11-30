using Content.Server._Sunrise.ClockworkCult.Structures;
using Content.Shared._Sunrise.ClockworkCult;
using Content.Shared._Sunrise.ClockworkCult.Components;
using Content.Shared._Sunrise.Disguise;
using Content.Shared.Alert;
using Content.Shared.Actions;
using Content.Shared.Damage;
using Content.Shared.Damage.Systems;
using Content.Shared.DoAfter;
using Content.Shared.Examine;
using Content.Shared.Interaction;
using Content.Shared.Mind;
using Content.Shared.Mind.Components;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Content.Shared.Silicons.Borgs;
using Content.Shared.Silicons.Borgs.Components;
using Content.Shared.Tools;
using Content.Shared.Tools.Systems;
using Robust.Server.Audio;
using Robust.Shared.Audio;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server._Sunrise.ClockworkCult.Mobs;

/// <summary>
/// Server system managing cogscarab wind-up decay/recharge, HUD alerts, manual winding,
/// zero-windup damage, and death/termination cleanup.
/// </summary>
public sealed partial class CogscarabSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private AudioSystem _audio = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedToolSystem _tool = default!;
    [Dependency] private SharedMindSystem _mind = default!;
    [Dependency] private DisguiseSystem _disguise = default!;
    [Dependency] private AlertsSystem _alerts = default!;
    [Dependency] private DamageableSystem _damageable = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private SharedBorgSystem _borg = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private ClockworkCultistSystem _cultist = default!;
    [Dependency] private CogscarabFabricatorSystem _fabricator = default!;
    [Dependency] private ClockworkConstructionPolicySystem _beaconPolicy = default!;
    [Dependency] private SharedActionsSystem _actions = default!;

    [Dependency] private EntityQuery<ClockworkCultistComponent> _cultistQuery = default!;
    [Dependency] private EntityQuery<CogscarabComponent> _scarabQuery = default!;
    [Dependency] private EntityQuery<BorgChassisComponent> _borgQuery = default!;
    [Dependency] private EntityQuery<MobStateComponent> _mobStateQuery = default!;
    [Dependency] private EntityQuery<TransformComponent> _xformQuery = default!;

    private readonly HashSet<Entity<HeraldsBeaconComponent>> _beaconLookupBuffer = new();

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<CogscarabComponent, MapInitEvent>(OnScarabMapInit);
        SubscribeLocalEvent<CogscarabComponent, MindAddedMessage>(OnScarabMindAdded);
        SubscribeLocalEvent<CogscarabComponent, InteractHandEvent>(OnInteractHand);
        SubscribeLocalEvent<CogscarabComponent, InteractUsingEvent>(OnInteractUsing);
        SubscribeLocalEvent<CogscarabComponent, WindUpCogscarabDoAfterEvent>(OnWindUpDoAfter);
        SubscribeLocalEvent<CogscarabComponent, ExaminedEvent>(OnExamined);
        SubscribeLocalEvent<CogscarabComponent, MobStateChangedEvent>(OnMobStateChanged);
        SubscribeLocalEvent<CogscarabComponent, EntityTerminatingEvent>(OnTerminating);
        SubscribeLocalEvent<CogscarabComponent, CogscarabHideActionEvent>(OnHideAction);
        SubscribeLocalEvent<CogscarabComponent, ComponentShutdown>(OnScarabShutdown);
        InitializeRechargeGuidance();
    }

    private void OnScarabMapInit(Entity<CogscarabComponent> ent, ref MapInitEvent args)
    {
        UpdateWindUpAlert(ent.Owner, ent.Comp);
        EnsureChassisActive(ent.Owner);
        _actions.AddAction(ent.Owner, ref ent.Comp.HideAction, ent.Comp.HideActionPrototype);
        _actions.AddAction(ent.Owner, ref ent.Comp.RechargeGuidanceAction, ent.Comp.RechargeGuidanceActionPrototype);
    }

    private void OnHideAction(Entity<CogscarabComponent> ent, ref CogscarabHideActionEvent args)
    {
        if (!args.Handled)
            args.Handled = TryToggleHide(ent.AsNullable());
    }

    public bool CanToggleHide(Entity<CogscarabComponent?> ent, bool quiet = false)
    {
        return Resolve(ent, ref ent.Comp, false) && !TerminatingOrDeleted(ent) &&
            !EntityManager.IsQueuedForDeletion(ent) && !_mobState.IsDead(ent.Owner);
    }

    public bool TryToggleHide(Entity<CogscarabComponent?> ent)
    {
        if (!CanToggleHide(ent) || !Resolve(ent, ref ent.Comp, false))
            return false;
        ent.Comp.Hidden = !ent.Comp.Hidden;
        _actions.SetToggled(ent.Comp.HideAction, ent.Comp.Hidden);
        Dirty(ent);
        return true;
    }

    private void OnScarabShutdown(Entity<CogscarabComponent> ent, ref ComponentShutdown args)
    {
        ent.Comp.Hidden = false;
        _actions.RemoveAction(ent.Comp.HideAction);
        _actions.RemoveAction(ent.Comp.RechargeGuidanceAction);
        RemCompDeferred<CogscarabRechargeGuidanceComponent>(ent.Owner);
    }

    private void OnScarabMindAdded(Entity<CogscarabComponent> ent, ref MindAddedMessage args)
    {
        EnsureChassisActive(ent.Owner);
    }

    private void EnsureChassisActive(EntityUid uid)
    {
        if (!_borgQuery.TryGetComponent(uid, out var chassis) || chassis.Active)
            return;

        if (_mind.TryGetMind(uid, out _, out _))
            _borg.SetActive((uid, chassis), true);
    }

    private void OnExamined(Entity<CogscarabComponent> ent, ref ExaminedEvent args)
    {
        if (!args.IsInDetailsRange)
            return;

        var seconds = (int) MathF.Ceiling(ent.Comp.WindUpSeconds);
        var percent = ent.Comp.MaxWindUpSeconds > 0f
            ? (int) MathF.Round(ent.Comp.WindUpSeconds / ent.Comp.MaxWindUpSeconds * 100f)
            : 0;
        args.PushMarkup(Loc.GetString("clockwork-cogscarab-examine-windup", ("seconds", seconds), ("percent", percent)));
    }

    private void OnMobStateChanged(Entity<CogscarabComponent> ent, ref MobStateChangedEvent args)
    {
        if (args.NewMobState != MobState.Dead)
            return;

        ReleaseFabricatorSlot(ent.Owner, ent.Comp);
        _cultist.TryDeconvertCultist(ent.Owner, silent: true);
        QueueDel(ent.Owner);
    }

    private void OnTerminating(Entity<CogscarabComponent> ent, ref EntityTerminatingEvent args)
    {
        ReleaseFabricatorSlot(ent.Owner, ent.Comp);
    }

    private void ReleaseFabricatorSlot(EntityUid uid, CogscarabComponent comp)
    {
        if (comp.Fabricator is { } fabUid)
            _fabricator.ReleaseSlot(fabUid, uid);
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

        return DoStartWindUp(scarab, user, used);
    }

    public bool CanStartWindUp(Entity<CogscarabComponent> scarab, EntityUid user, EntityUid? used, bool quiet = false)
    {
        if (!_cultistQuery.HasComp(user) && !_scarabQuery.HasComp(user))
        {
            if (!quiet)
                _popup.PopupEntity(Loc.GetString("clockwork-cogscarab-windup-not-cultist"), scarab.Owner, user, PopupType.SmallCaution);
            return false;
        }

        if (used != null && !_tool.HasQuality(used.Value, scarab.Comp.AnchoringQuality))
            return false;

        if (scarab.Comp.WindUpSeconds >= scarab.Comp.MaxWindUpSeconds)
        {
            if (!quiet)
                _popup.PopupEntity(Loc.GetString("clockwork-cogscarab-already-wound"), scarab.Owner, user, PopupType.Medium);
            return false;
        }

        return true;
    }

    private bool DoStartWindUp(Entity<CogscarabComponent> scarab, EntityUid user, EntityUid? used)
    {
        var doAfterArgs = new DoAfterArgs(
            EntityManager,
            user,
            TimeSpan.FromSeconds(scarab.Comp.WindUpDuration),
            new WindUpCogscarabDoAfterEvent(),
            scarab.Owner,
            target: scarab.Owner,
            used: used)
        {
            BreakOnDamage = true,
            BreakOnMove = true,
            NeedHand = true
        };

        if (!_doAfter.TryStartDoAfter(doAfterArgs))
            return false;

        _popup.PopupEntity(Loc.GetString("clockwork-cogscarab-winding-start", ("user", user), ("target", scarab.Owner)), scarab.Owner, user);
        return true;
    }

    private void OnWindUpDoAfter(Entity<CogscarabComponent> ent, ref WindUpCogscarabDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled)
            return;

        if (!CanStartWindUp(ent, args.User, args.Used))
            return;

        args.Handled = true;

        ent.Comp.WindUpSeconds = ent.Comp.MaxWindUpSeconds;
        ent.Comp.LowWindUpWarned = false;
        UpdateWindUpAlert(ent.Owner, ent.Comp);

        if (ent.Comp.RatchetSound != null)
            _audio.PlayPvs(ent.Comp.RatchetSound, ent.Owner);
        _popup.PopupEntity(Loc.GetString("clockwork-cogscarab-wound-up", ("user", args.User), ("target", ent.Owner)), ent.Owner);
    }

    private void UpdateWindUpAlert(EntityUid uid, CogscarabComponent scarab)
    {
        // По DM windup_display-1 = полный завод (150 с), windup_display-6 = разряжен (0 с)
        const short fullSeverity = 1;
        const short emptySeverity = 6;
        var fraction = scarab.MaxWindUpSeconds > 0 ? Math.Clamp(scarab.WindUpSeconds / scarab.MaxWindUpSeconds, 0f, 1f) : 0f;
        var severity = (short) Math.Clamp(emptySeverity - (int) MathF.Round(fraction * (emptySeverity - fullSeverity)), fullSeverity, emptySeverity);
        if (scarab.LastAlertSeverity == severity)
            return;

        scarab.LastAlertSeverity = severity;
        _alerts.ShowAlert(uid, scarab.WindUpAlertId, severity);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        UpdateRechargeGuidance();

        var curTime = _timing.CurTime;
        var query = EntityQueryEnumerator<CogscarabComponent, TransformComponent>();

        while (query.MoveNext(out var uid, out var scarab, out _))
        {
            if (Paused(uid) || curTime < scarab.NextTick)
                continue;

            scarab.NextTick = curTime + scarab.WindUpTickInterval;

            if (_mobStateQuery.TryGetComponent(uid, out var mobState) && _mobState.IsDead(uid, mobState))
                continue;

            var nearActiveBeacon = IsNearRechargeBeacon((uid, scarab));

            if (nearActiveBeacon)
            {
                scarab.WindUpSeconds = MathF.Min(scarab.MaxWindUpSeconds, scarab.WindUpSeconds + scarab.BeaconWindUpRate * (float) scarab.WindUpTickInterval.TotalSeconds);
                if (scarab.WindUpSeconds > scarab.MaxWindUpSeconds * scarab.LowWindUpThreshold)
                    scarab.LowWindUpWarned = false;
            }
            else
            {
                scarab.WindUpSeconds = MathF.Max(0f, scarab.WindUpSeconds - (float) scarab.WindUpTickInterval.TotalSeconds);

                if (scarab.WindUpSeconds <= scarab.MaxWindUpSeconds * scarab.LowWindUpThreshold && !scarab.LowWindUpWarned)
                {
                    scarab.LowWindUpWarned = true;
                    TryStartRechargeGuidance((uid, scarab), automatic: true);
                }

                if (scarab.WindUpSeconds <= 0f)
                {
                    _damageable.TryChangeDamage(uid, scarab.ZeroWindUpDamage * (float) scarab.WindUpTickInterval.TotalSeconds, ignoreResistances: true);
                }
            }

            UpdateWindUpAlert(uid, scarab);
        }
    }
}
