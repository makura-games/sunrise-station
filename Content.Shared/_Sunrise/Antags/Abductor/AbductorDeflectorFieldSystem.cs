using Robust.Shared.GameStates;
using Robust.Shared.Physics.Events;

namespace Content.Shared._Sunrise.Antags.Abductor;

[RegisterComponent, NetworkedComponent]
public sealed partial class AbductorDeflectorFieldComponent : Component;

public sealed partial class AbductorDeflectorFieldSystem : EntitySystem
{
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<AbductorDeflectorFieldComponent, PreventCollideEvent>(OnPreventCollide);
    }

    private void OnPreventCollide(Entity<AbductorDeflectorFieldComponent> ent, ref PreventCollideEvent args)
    {
        if (HasComp<AbductorComponent>(args.OtherEntity))
            args.Cancelled = true;
    }
}
