using Content.Shared.Cuffs.Components;
using Robust.Shared.Containers;

namespace Content.Server._Sunrise.Antags.Abductor;

[RegisterComponent]
public sealed partial class AbductorHandcuffsComponent : Component;

public sealed class AbductorHandcuffsSystem : EntitySystem
{
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<AbductorHandcuffsComponent, EntGotRemovedFromContainerMessage>(OnRemoved);
    }

    private void OnRemoved(Entity<AbductorHandcuffsComponent> ent, ref EntGotRemovedFromContainerMessage args)
    {
        if (args.Container.ID == "Cuffable" && HasComp<CuffableComponent>(args.Container.Owner))
            QueueDel(ent);
    }
}
