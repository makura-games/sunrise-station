using Robust.Shared.GameObjects;

namespace Content.Shared.Projectiles;

public abstract partial class SharedProjectileSystem
{
    /// <summary>
    /// Внедряет оружие при завершающем ударе из захвата через штатную систему снарядов.
    /// </summary>
    public void EmbedGrabWeapon(EntityUid weapon, EntityUid target, EntityUid user, EmbeddableProjectileComponent component)
    {
        if (component.EmbeddedIntoUid == null)
            EmbedAttach(weapon, target, user, component);
    }
}
