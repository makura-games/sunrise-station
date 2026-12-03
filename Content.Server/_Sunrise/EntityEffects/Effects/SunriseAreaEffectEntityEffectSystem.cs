using Content.Shared._Sunrise.EntityEffects.Effects;
using Content.Server._Sunrise.AreaEffects;
using Content.Shared.EntityEffects;

namespace Content.Server._Sunrise.EntityEffects.Effects;

/// <summary>Обрабатывает SunriseAreaEffect, применяя вложенные эффекты к сущностям вокруг его цели.</summary>
public sealed partial class SunriseAreaEffectEntityEffectSystem : EntityEffectSystem<TransformComponent, SunriseAreaEffect>
{
    [Dependency] private AreaEffectSystem _area = default!;

    private readonly Stack<HashSet<EntityUid>> _targetBuffers = new();

    protected override void Effect(Entity<TransformComponent> entity, ref EntityEffectEvent<SunriseAreaEffect> args)
    {
        // Вложенный SunriseAreaEffect получает отдельный буфер, сохраняя выборку внешнего вызова.
        var targets = _targetBuffers.TryPop(out var buffer) ? buffer : new HashSet<EntityUid>();
        try
        {
            for (var pass = 0; pass < Math.Clamp(args.Effect.Passes, 1, 32); pass++)
            {
                if (TerminatingOrDeleted(entity) || EntityManager.IsQueuedForDeletion(entity))
                    break;
                _area.ApplyInRange(entity.Comp.Coordinates, args.Effect.Targets, args.Effect.Effects,
                    entity.Owner, args.Scale, args.User, buffer: targets);
            }
        }
        finally
        {
            targets.Clear();
            _targetBuffers.Push(targets);
        }
    }
}
