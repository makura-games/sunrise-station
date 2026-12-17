using Content.Shared._Sunrise.Temperature;
using Content.Shared.Ghost.Components;
using Content.Shared.Temperature.Components;
using Robust.Shared.Player;

namespace Content.Server._Sunrise.Temperature;

/// <summary>
/// Серверная система отслеживания температуры тела и обновления замедления от переохлаждения.
/// </summary>
public sealed partial class TemperatureSlowdownSystem : EntitySystem
{
    /// <summary>
    /// Зависимость от общей системы замедления при переохлаждении.
    /// </summary>
    [Dependency] private SharedTemperatureSlowdownSystem _sharedSlowdown = default!;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<PlayerAttachedEvent>(OnPlayerAttached);
        SubscribeLocalEvent<TemperatureSlowdownComponent, ComponentStartup>(OnComponentStartup);
    }

    private void OnPlayerAttached(PlayerAttachedEvent args)
    {
        if (HasComp<GhostComponent>(args.Entity) || !HasComp<TemperatureComponent>(args.Entity))
            return;

        EnsureComp<TemperatureSlowdownComponent>(args.Entity);
    }

    private void OnComponentStartup(Entity<TemperatureSlowdownComponent> ent, ref ComponentStartup args)
    {
        if (TryComp<TemperatureComponent>(ent.Owner, out var temp))
            _sharedSlowdown.UpdateSlowdownForTemperature(ent.Owner, ent.Comp, temp.Temperature);
    }

    /// <inheritdoc/>
    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var query = EntityQueryEnumerator<TemperatureSlowdownComponent, TemperatureComponent>();
        while (query.MoveNext(out var uid, out var slowdown, out var temp))
        {
            slowdown.Accumulator += frameTime;
            if (slowdown.Accumulator < slowdown.UpdateInterval)
                continue;

            slowdown.Accumulator = 0f;
            _sharedSlowdown.UpdateSlowdownForTemperature(uid, slowdown, temp.Temperature);
        }
    }
}
