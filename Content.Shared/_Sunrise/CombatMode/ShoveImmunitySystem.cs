using Content.Shared.Actions.Events;

namespace Content.Shared._Sunrise.CombatMode;

/// <summary>
/// Отменяет толчки по сущностям с <see cref="ShoveImmunityComponent"/>.
/// </summary>
public sealed partial class ShoveImmunitySystem : EntitySystem
{
    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<ShoveImmunityComponent, DisarmAttemptEvent>(OnDisarmAttempt);
    }

    private void OnDisarmAttempt(Entity<ShoveImmunityComponent> ent, ref DisarmAttemptEvent args)
    {
        args.Cancelled = true;
    }
}
