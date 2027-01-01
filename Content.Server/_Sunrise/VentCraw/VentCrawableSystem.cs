using System.Linq;
using Content.Server.Ghost;
using Content.Server.NodeContainer.EntitySystems;
using Content.Server.Popups;
using Content.Shared._Sunrise.VentCraw;
using Content.Shared._Sunrise.VentCraw.Components;
using Content.Shared.Atmos;
using Content.Shared.Atmos.Components;
using Content.Shared.Destructible;
using Content.Shared.DoAfter;
using Content.Shared.Mind;
using Content.Shared.Mobs;
using Content.Shared.Movement.Components;
using Content.Shared.Movement.Systems;
using Content.Shared.Tools.Components;
using Content.Shared.Verbs;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Containers;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Server._Sunrise.VentCraw;

/// <summary>Вход в вентиляцию, управление пассажиром и безопасная высадка.</summary>
public sealed partial class VentCrawableSystem : SharedVentCrawableSystem
{
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private PopupSystem _popup = default!;
    [Dependency] private SharedMoverController _mover = default!;
    [Dependency] private SharedMindSystem _minds = default!;
    [Dependency] private GhostSystem _ghost = default!;
    [Dependency] private SharedEyeSystem _eye = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private IGameTiming _gameTiming = default!;

    private static readonly TimeSpan CrawlDelay = TimeSpan.FromSeconds(0.5);

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        UpdatesAfter.Add(typeof(NodeGroupSystem));
    }

    [SubscribeLocalEvent]
    private void OnGetVerbs(Entity<VentCrawEntryComponent> ent, ref GetVerbsEvent<AlternativeVerb> args)
    {
        var user = args.User;
        if (!args.CanAccess || !args.CanInteract || !CanEnter(ent, user, out var crawler))
            return;

        args.Verbs.Add(new AlternativeVerb
        {
            Act = () => TryStartEntry(ent, user, crawler),
            Text = Loc.GetString("comp-climbable-verb-climb"),
        });
    }

    [SubscribeLocalEvent]
    private void OnEnter(Entity<VentCrawlerComponent> ent, ref EnterVentDoAfterEvent args)
    {
        if (!args.Handled && !args.Cancelled && args.Args.Target is { } target)
            args.Handled = TryEnter(target, ent);
    }

    [SubscribeLocalEvent]
    private void OnHolderStartup(Entity<VentCrawHolderComponent> ent, ref ComponentStartup args)
    {
        ent.Comp.Container = _containers.EnsureContainer<Container>(ent, nameof(VentCrawHolderComponent));
    }

    [SubscribeLocalEvent]
    private void OnRemoved(Entity<BeingVentCrawComponent> ent, ref EntGotRemovedFromContainerMessage args)
    {
        if (args.Container.Owner != ent.Comp.Holder)
            return;

        if (TryComp<RelayInputMoverComponent>(ent, out var relay) && relay.RelayEntity == ent.Comp.Holder)
            RemComp(ent.Owner, relay);

        RemComp(ent.Owner, ent.Comp);
        if (!TerminatingOrDeleted(args.Container.Owner) && args.Container.ContainedEntities.Count == 0)
            QueueDel(args.Container.Owner);
    }

    [SubscribeLocalEvent]
    private void OnHolderShutdown(Entity<VentCrawHolderComponent> ent, ref ComponentShutdown args)
    {
        if (!TerminatingOrDeleted(ent))
            Exit(ent);
    }

    [SubscribeLocalEvent]
    private void OnHolderTerminating(Entity<VentCrawHolderComponent> ent, ref EntityTerminatingEvent args)
    {
        // Высаживаем до рекурсивного удаления детей, кроме случая удаления всего грида.
        if (!TerminatingOrDeleted(Transform(ent).ParentUid))
            Exit(ent);
    }

    [SubscribeLocalEvent]
    private void OnBreak(Entity<VentCrawTubeComponent> ent, ref BreakageEventArgs args)
    {
        ent.Comp.Ports = ent.Comp.Links = 0;
        Dirty(ent);
    }

    [SubscribeLocalEvent]
    private void OnMobStateChanged(Entity<BeingVentCrawComponent> ent, ref MobStateChangedEvent args)
    {
        if (args.NewMobState != MobState.Dead)
            return;

        if (TryComp<VentCrawHolderComponent>(ent.Comp.Holder, out var holder))
            Exit((ent.Comp.Holder, holder));

        if (args.OldMobState == MobState.Critical && TryComp<ActorComponent>(ent, out var actor) &&
            _minds.TryGetMind(actor.PlayerSession, out var mindId, out var mind))
            _ghost.OnGhostAttempt(mindId, true, viaCommand: true, mind: mind);
    }

    /// <summary>После завершения действия повторно проверяет вход и создаёт держатель на гриде.</summary>
    public bool TryEnter(EntityUid entry, EntityUid user)
    {
        if (!CanEnter(entry, user, out _) || IsSealed(entry, user) ||
            !TryComp<VentCrawTubeComponent>(entry, out var tube))
            return false;

        var layer = CompOrNull<AtmosPipeLayersComponent>(entry)?.CurrentPipeLayer ?? AtmosPipeLayer.Primary;
        var inlet = SharedVentTubeSystem.Directions(tube.Ports, layer);
        if (inlet == PipeDirection.None)
            return false;

        var uid = Spawn(VentCrawEntryComponent.HolderPrototypeId, Transform(entry).Coordinates);
        var holder = Comp<VentCrawHolderComponent>(uid);
        if (!_containers.Insert(user, holder.Container))
        {
            QueueDel(uid);
            return false;
        }

        holder.CurrentTube = entry;
        holder.Layer = layer;
        holder.Inlet = inlet;
        Dirty(uid, holder);

        var passenger = AddComp<BeingVentCrawComponent>(user);
        passenger.Holder = uid;
        Dirty(user, passenger);
        _mover.SetRelay(user, uid);
        return true;
    }

    /// <inheritdoc/>
    protected override void OnVisibilityChanged(EntityUid uid, bool visible)
    {
        _eye.RefreshVisibilityMask(uid);
    }

    /// <inheritdoc/>
    protected override void Exit(Entity<VentCrawHolderComponent> ent)
    {
        if (ent.Comp.Exiting)
            return;

        ent.Comp.Exiting = true;
        foreach (var passenger in ent.Comp.Container.ContainedEntities.ToArray())
            _containers.Remove(passenger, ent.Comp.Container, force: true);

        if (!TerminatingOrDeleted(ent))
            QueueDel(ent);
    }

    /// <inheritdoc/>
    protected override void OnArrived(Entity<VentCrawHolderComponent> ent)
    {
        if (_gameTiming.CurTime < ent.Comp.LastCrawl + CrawlDelay)
            return;

        ent.Comp.LastCrawl = _gameTiming.CurTime;
        _audio.PlayPvs(ent.Comp.CrawlSound, ent.Owner);
    }

    private void TryStartEntry(EntityUid entry, EntityUid user, VentCrawlerComponent crawler)
    {
        if (!CanEnter(entry, user, out _) || IsSealed(entry, user))
            return;

        var args = new DoAfterArgs(EntityManager, user, crawler.EnterDelay, new EnterVentDoAfterEvent(), user, entry, user)
        {
            BreakOnMove = true,
        };
        _doAfter.TryStartDoAfter(args);
    }

    private bool CanEnter(EntityUid entry, EntityUid user, out VentCrawlerComponent crawler)
    {
        return TryComp(user, out crawler!) && !HasComp<BeingVentCrawComponent>(user) &&
               HasComp<VentCrawEntryComponent>(entry) && Transform(entry).Anchored;
    }

    private bool IsSealed(EntityUid entry, EntityUid user)
    {
        if (!TryComp<WeldableComponent>(entry, out var weldable) || !weldable.IsWelded)
            return false;

        _popup.PopupEntity(Loc.GetString("entity-storage-component-welded-shut-message"), user);
        return true;
    }
}
