using Content.Shared.ActionBlocker;
using Content.Shared.Interaction.Events;
using Content.Shared.Movement.Events;
using Robust.Shared.GameStates;

namespace Content.Shared._Sunrise.Silicons;

[RegisterComponent, NetworkedComponent]
public sealed partial class BorgLockdownComponent : Component
{
    // Только серверу нужно знать, чей приказ отменить при разрыве связи.
    public EntityUid? LockingAi;
}

public sealed partial class BorgLockdownSystem : EntitySystem
{
    [Dependency] private ActionBlockerSystem _blocker = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<BorgLockdownComponent, ComponentStartup>(OnStartup);
        SubscribeLocalEvent<BorgLockdownComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<BorgLockdownComponent, UpdateCanMoveEvent>(OnMove);
        SubscribeLocalEvent<BorgLockdownComponent, InteractionAttemptEvent>(OnInteract);
        SubscribeLocalEvent<BorgLockdownComponent, AttackAttemptEvent>(OnAttack);
        SubscribeLocalEvent<BorgLockdownComponent, UseAttemptEvent>(OnUse);
    }

    private void OnStartup(Entity<BorgLockdownComponent> ent, ref ComponentStartup args) => _blocker.UpdateCanMove(ent);

    private void OnShutdown(Entity<BorgLockdownComponent> ent, ref ComponentShutdown args)
    {
        if (!TerminatingOrDeleted(ent))
            _blocker.UpdateCanMove(ent);
    }

    private static void OnMove(Entity<BorgLockdownComponent> ent, ref UpdateCanMoveEvent args)
    {
        if (ent.Comp.LifeStage < ComponentLifeStage.Stopping)
            args.Cancel();
    }

    private static void OnInteract(Entity<BorgLockdownComponent> ent, ref InteractionAttemptEvent args) => args.Cancelled = true;
    private static void OnAttack(Entity<BorgLockdownComponent> ent, ref AttackAttemptEvent args) => args.Cancel();
    private static void OnUse(Entity<BorgLockdownComponent> ent, ref UseAttemptEvent args) => args.Cancel();
}
