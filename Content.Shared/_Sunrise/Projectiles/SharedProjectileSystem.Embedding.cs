using System.Numerics;
using Content.Shared._Sunrise.Projectiles;
using Content.Shared.Throwing;

namespace Content.Shared.Projectiles;

public abstract partial class SharedProjectileSystem
{
    private static readonly Vector2 HeldEmbedEdgePos = new(0.28f, 0.08f);

    /// <summary>Застревание во владельце после сброса предмета без имитации броска.</summary>
    public bool TryEmbedHeldItem(Entity<EmbeddedDamageComponent?> item, EntityUid target)
    {
        if (!CanEmbedHeldItem(item, target))
            return false;

        EmbedAttach(item.Owner, target, target, Comp<EmbeddableProjectileComponent>(item));

        var xform = Transform(item.Owner);
        if (xform.ParentUid == target)
        {
            _transform.SetLocalPosition(item.Owner, HeldEmbedEdgePos, xform);
            var angleOffset = TryComp<ThrowingAngleComponent>(item.Owner, out var throwingAngle)
                ? throwingAngle.Angle
                : Angle.Zero;
            _transform.SetLocalRotation(item.Owner, (-HeldEmbedEdgePos).ToWorldAngle() + angleOffset, xform);
        }

        return true;
    }

    public bool CanEmbedHeldItem(Entity<EmbeddedDamageComponent?> item, EntityUid target, bool quiet = false)
    {
        return !TerminatingOrDeleted(item.Owner) && Resolve(item, ref item.Comp, false) &&
               !TerminatingOrDeleted(target) && Transform(item).ParentUid != target &&
               TryComp<EmbeddableProjectileComponent>(item, out var projectile) && projectile.EmbeddedIntoUid == null;
    }
}
