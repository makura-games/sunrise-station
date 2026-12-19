using Content.Server._Sunrise.Soul;
using Content.Shared._Sunrise.ClockworkCult.Components;
using Content.Shared.Body.Components;
using Content.Shared.Interaction;
using Content.Shared.Mobs.Components;
using Content.Shared.Silicons.Borgs.Components;
using Content.Shared.Stunnable;

namespace Content.Server._Sunrise.ClockworkCult.Items;

/// <summary>Отклоняет использование сосуда души посторонними.</summary>
public sealed partial class ClockworkItemSystem : EntitySystem
{
    [Dependency] private SharedStunSystem _stun = default!;
    [Dependency] private EntityQuery<ClockworkCultistComponent> _cultistQuery = default!;
    [Dependency] private EntityQuery<ClockworkSoulVesselComponent> _vesselQuery = default!;
    [Dependency] private EntityQuery<MarauderShellComponent> _marauderShellQuery = default!;
    [Dependency] private EntityQuery<MobStateComponent> _mobStateQuery = default!;
    [Dependency] private EntityQuery<BrainComponent> _brainQuery = default!;
    [Dependency] private EntityQuery<BorgBrainComponent> _borgBrainQuery = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<ClockworkSoulVesselComponent, AfterInteractEvent>(OnCapture,
            before: [typeof(SoulCaptureSystem)]);
    }

    private void OnCapture(Entity<ClockworkSoulVesselComponent> vessel, ref AfterInteractEvent args)
    {
        if (!args.Handled && args.CanReach && args.Target is { } target &&
            TryRejectCapture(vessel.AsNullable(), args.User, target))
            args.Handled = true;
    }

    public bool CanRejectCapture(Entity<ClockworkSoulVesselComponent?> vessel, EntityUid user,
        EntityUid target, bool quiet = false)
    {
        return Resolve(vessel, ref vessel.Comp, false) && !_cultistQuery.HasComp(user) &&
               target != user && !_vesselQuery.HasComp(target) &&
               !_marauderShellQuery.HasComp(target) &&
               (_mobStateQuery.HasComp(target) || _brainQuery.HasComp(target) || _borgBrainQuery.HasComp(target));
    }

    public bool TryRejectCapture(Entity<ClockworkSoulVesselComponent?> vessel, EntityUid user, EntityUid target)
    {
        if (!CanRejectCapture(vessel, user, target))
            return false;

        _stun.TryUpdateParalyzeDuration(user, TimeSpan.FromSeconds(10));
        return true;
    }
}
