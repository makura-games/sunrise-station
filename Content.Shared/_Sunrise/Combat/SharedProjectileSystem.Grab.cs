using Robust.Shared.GameObjects;

namespace Content.Shared.Projectiles;

public abstract partial class SharedProjectileSystem
{
    /// <summary>
    /// Внедряет нож при завершающем ударе из захвата через штатную систему снарядов.
    /// </summary>
    public void EmbedGrabKnife(EntityUid knife, EntityUid target, EntityUid user, EmbeddableProjectileComponent component)
    {
        if (component.EmbeddedIntoUid == null)
            EmbedAttach(knife, target, user, component);
    }
}
