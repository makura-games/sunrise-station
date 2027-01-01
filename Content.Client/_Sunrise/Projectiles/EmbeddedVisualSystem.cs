using Content.Shared.Projectiles;
using Robust.Client.GameObjects;
using Robust.Shared.Containers;

namespace Content.Client._Sunrise.Projectiles;

/// <summary>
/// Снимает скрытие контейнера у застрявшего предмета, если он был встроен сразу из руки.
/// </summary>
public sealed partial class EmbeddedVisualSystem : EntitySystem
{
    [Dependency] private SpriteSystem _sprite = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<EmbeddableProjectileComponent, ComponentStartup>(OnStartup);
        SubscribeLocalEvent<EmbeddableProjectileComponent, AfterAutoHandleStateEvent>(OnHandleState);
        SubscribeLocalEvent<EmbeddableProjectileComponent, EntGotRemovedFromContainerMessage>(OnRemovedFromContainer);
    }

    private void OnStartup(Entity<EmbeddableProjectileComponent> ent, ref ComponentStartup args)
    {
        if (ent.Comp.EmbeddedIntoUid is { } target)
            SyncOcclusion(ent.Owner, target);
    }

    private void OnHandleState(Entity<EmbeddableProjectileComponent> ent, ref AfterAutoHandleStateEvent args)
    {
        if (ent.Comp.EmbeddedIntoUid is { } target)
            SyncOcclusion(ent.Owner, target);
    }

    private void OnRemovedFromContainer(Entity<EmbeddableProjectileComponent> ent, ref EntGotRemovedFromContainerMessage args)
    {
        if (ent.Comp.EmbeddedIntoUid is { } target)
            SyncOcclusion(ent.Owner, target);
    }

    private void SyncOcclusion(EntityUid uid, EntityUid target)
    {
        if (!TryComp<SpriteComponent>(uid, out var sprite))
            return;

        var targetOccluded = TryComp<SpriteComponent>(target, out var targetSprite) && targetSprite.ContainerOccluded;
        _sprite.SetContainerOccluded((uid, sprite), targetOccluded);
    }
}
