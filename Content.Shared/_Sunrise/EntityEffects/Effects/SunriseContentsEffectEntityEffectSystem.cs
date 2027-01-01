using Content.Shared.EntityEffects;
using Content.Shared.Whitelist;
using Robust.Shared.Containers;

namespace Content.Shared._Sunrise.EntityEffects.Effects;

/// <summary>Применяет стандартные эффекты к сущности и её вложенным контейнерам с ограничением обхода.</summary>
/// <inheritdoc cref="EntityEffectSystem{T,TEffect}"/>
public sealed partial class SunriseContentsEffectEntityEffectSystem : EntityEffectSystem<MetaDataComponent, SunriseContentsEffect>
{
    [Dependency] private SharedEntityEffectsSystem _effects = default!;
    [Dependency] private EntityWhitelistSystem _whitelist = default!;

    protected override void Effect(Entity<MetaDataComponent> entity, ref EntityEffectEvent<SunriseContentsEffect> args)
    {
        if (args.Effect.Effects.Length == 0 || args.Effect.MaximumEntities <= 0)
            return;

        var pending = new Queue<EntityUid>();
        var visited = new HashSet<EntityUid>();
        pending.Enqueue(entity.Owner);
        while (pending.TryDequeue(out var target) && visited.Count < args.Effect.MaximumEntities)
        {
            if (!visited.Add(target) || TerminatingOrDeleted(target) || EntityManager.IsQueuedForDeletion(target) ||
                _whitelist.IsWhitelistPass(args.Effect.Blacklist, target))
                continue;

            // Снимок содержимого сохраняет обход, если эффект изменит контейнеры.
            if (TryComp<ContainerManagerComponent>(target, out var manager))
            {
                foreach (var container in manager.Containers.Values)
                foreach (var item in container.ContainedEntities)
                    pending.Enqueue(item);
            }
            _effects.TryApplyEffects(target, args.Effect.Effects, args.Scale, args.User);
        }
    }
}

/// <inheritdoc cref="EntityEffect"/>
public sealed partial class SunriseContentsEffect : EntityEffectBase<SunriseContentsEffect>
{
    [DataField(required: true)]
    public EntityEffect[] Effects = [];

    [DataField]
    public EntityWhitelist? Blacklist;

    [DataField]
    public int MaximumEntities = 128;

}
