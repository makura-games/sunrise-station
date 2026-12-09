using Content.Shared._Sunrise.Biocode;
using Content.Shared.Hands;
using Content.Shared.Hands.Components;
using Content.Shared.NPC.Prototypes;
using Robust.Shared.Containers;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;

namespace Content.Shared._Sunrise.FiringPins;

public sealed partial class SyndicateFiringPinSystem : EntitySystem
{
    [Dependency] private BiocodeSystem _biocode = default!;
    [Dependency] private INetManager _net = default!;
    [Dependency] private FiringPinSystem _firingPins = default!;

    private readonly HashSet<ProtoId<NpcFactionPrototype>> _factions = ["Syndicate"];

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<SyndicateFiringPinComponent, FiringPinFireAttemptEvent>(OnFireAttempt);
        SubscribeLocalEvent<FiringPinHolderComponent, GotEquippedHandEvent>(OnEquipped);
        SubscribeLocalEvent<FiringPinHolderComponent, EntInsertedIntoContainerMessage>(OnInserted);
    }

    private void OnFireAttempt(Entity<SyndicateFiringPinComponent> ent, ref FiringPinFireAttemptEvent args)
    {
        if (_net.IsServer)
            SetPermission(ent, args.User);

        if (!ent.Comp.CanUse)
            args.Cancelled = true;
    }

    private void OnEquipped(Entity<FiringPinHolderComponent> ent, ref GotEquippedHandEvent args)
    {
        if (!_net.IsServer)
            return;

        foreach (var pin in ent.Comp.PinContainer.ContainedEntities)
        {
            if (TryComp<SyndicateFiringPinComponent>(pin, out var component))
                SetPermission((pin, component), args.User);
        }
    }

    private void OnInserted(Entity<FiringPinHolderComponent> ent, ref EntInsertedIntoContainerMessage args)
    {
        _firingPins.OnPinInserted(ent, ref args);
        if (!_net.IsServer || args.Container.ID != FiringPinHolderComponent.PinContainerName ||
            !TryComp<SyndicateFiringPinComponent>(args.Entity, out var component))
            return;

        var holder = Transform(ent).ParentUid;
        if (HasComp<HandsComponent>(holder))
            SetPermission((args.Entity, component), holder);
        else if (component.CanUse)
        {
            component.CanUse = false;
            Dirty(args.Entity, component);
        }
    }

    private void SetPermission(Entity<SyndicateFiringPinComponent> ent, EntityUid user)
    {
        var canUse = _biocode.CanUse(user, _factions);
        if (ent.Comp.CanUse == canUse)
            return;

        ent.Comp.CanUse = canUse;
        Dirty(ent);
    }
}
