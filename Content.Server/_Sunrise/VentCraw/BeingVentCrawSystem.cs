using Content.Server.Atmos.EntitySystems;
using Content.Server.Body.Systems;
using Content.Shared._Sunrise.VentCraw.Components;
using Content.Shared.Atmos;

namespace Content.Server._Sunrise.VentCraw;

/// <summary>Для всех видов газообмена используется смесь входного порта.</summary>
public sealed partial class BeingVentCrawSystem : EntitySystem
{
    [Dependency] private VentCrawTubeSystem _tubes = default!;

    [SubscribeLocalEvent]
    private void OnGetAir(Entity<BeingVentCrawComponent> ent, ref AtmosExposedGetAirEvent args)
    {
        if (args.Handled || GetAir(ent.Comp) is not { } air)
            return;

        args.Gas = air;
        args.Handled = true;
    }

    [SubscribeLocalEvent]
    private void OnInhale(Entity<BeingVentCrawComponent> ent, ref InhaleLocationEvent args)
    {
        if (args.Gas == null && GetAir(ent.Comp) is { } air)
            args.Gas = air;
    }

    [SubscribeLocalEvent]
    private void OnExhale(Entity<BeingVentCrawComponent> ent, ref ExhaleLocationEvent args)
    {
        if (args.Gas == null && GetAir(ent.Comp) is { } air)
            args.Gas = air;
    }

    private GasMixture? GetAir(BeingVentCrawComponent passenger)
    {
        return TryComp<VentCrawHolderComponent>(passenger.Holder, out var holder)
            ? _tubes.GetInlet(holder)?.Air
            : null;
    }
}
