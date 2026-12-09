using Content.Shared.Mindshield;

namespace Content.Shared._Sunrise.FiringPins;

public sealed partial class MindShieldFiringPinSystem : EntitySystem
{
    [Dependency] private MindShieldSystem _mindShield = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<MindShieldFiringPinComponent, FiringPinFireAttemptEvent>(OnFireAttempt);
    }

    private void OnFireAttempt(Entity<MindShieldFiringPinComponent> ent, ref FiringPinFireAttemptEvent args)
    {
        _mindShield.GetMindshieldStatus(args.User, out var protectedMind, out var visibleMindShield);
        if (!protectedMind && !visibleMindShield)
            args.Cancelled = true;
    }
}
