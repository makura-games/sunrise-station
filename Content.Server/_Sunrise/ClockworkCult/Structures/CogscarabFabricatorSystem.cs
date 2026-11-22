using Content.Shared._Sunrise.ClockworkCult.Components;
using Content.Shared._Sunrise.Disguise;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Robust.Server.Audio;
using Robust.Shared.Timing;

namespace Content.Server._Sunrise.ClockworkCult.Structures;

public sealed partial class CogscarabFabricatorSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private DisguiseSystem _disguise = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private AudioSystem _audio = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private SharedPopupSystem _popup = default!;

    [Dependency] private EntityQuery<TransformComponent> _xformQuery = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<CogscarabFabricatorComponent, ComponentStartup>(OnStartup);
        SubscribeLocalEvent<CogscarabFabricatorComponent, AnchorStateChangedEvent>(OnAnchorChanged);
    }

    private void OnStartup(Entity<CogscarabFabricatorComponent> ent, ref ComponentStartup args)
    {
        if (ent.Comp.NextProduction == TimeSpan.Zero)
            ent.Comp.NextProduction = _timing.CurTime + TimeSpan.FromSeconds(ent.Comp.ProductionInterval);

        UpdateVisualState(ent.Owner);
    }

    private void OnAnchorChanged(Entity<CogscarabFabricatorComponent> ent, ref AnchorStateChangedEvent args)
    {
        if (args.Anchored)
            ent.Comp.NextProduction = _timing.CurTime + TimeSpan.FromSeconds(ent.Comp.ProductionInterval);

        UpdateVisualState(ent.Owner, args.Anchored);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var curTime = _timing.CurTime;
        var query = EntityQueryEnumerator<CogscarabFabricatorComponent, TransformComponent>();

        while (query.MoveNext(out var uid, out var fab, out var xform))
        {
            if (!xform.Anchored || _disguise.IsDisguised(uid))
                continue;

            fab.ProducedEntities.RemoveAll(ent => Deleted(ent) || _mobState.IsDead(ent));

            if (fab.ProducedEntities.Count >= fab.MaxActiveDrones)
            {
                if (fab.NextProduction < curTime + TimeSpan.FromSeconds(fab.ProductionInterval))
                    fab.NextProduction = curTime + TimeSpan.FromSeconds(fab.ProductionInterval);
                continue;
            }

            if (curTime < fab.NextProduction)
                continue;

            fab.NextProduction = curTime + TimeSpan.FromSeconds(fab.ProductionInterval);

            var shell = Spawn(fab.ShellPrototype, xform.Coordinates);
            if (TryComp<CogscarabShellComponent>(shell, out var shellComp))
            {
                shellComp.Fabricator = uid;
            }
            fab.ProducedEntities.Add(shell);

            if (fab.ProduceSound != null)
                _audio.PlayPvs(fab.ProduceSound, uid);

            _popup.PopupCoordinates(Loc.GetString("clockwork-fabricator-produced-scarab"), xform.Coordinates);
        }
    }

    private void UpdateVisualState(EntityUid uid, bool? anchoredOverride = null)
    {
        var isAnchored = anchoredOverride ?? (_xformQuery.TryGetComponent(uid, out var xform) && xform.Anchored);
        _appearance.SetData(
            uid,
            CogscarabFabricatorVisuals.State,
            isAnchored ? CogscarabFabricatorVisualState.On : CogscarabFabricatorVisualState.Off);
    }
}
