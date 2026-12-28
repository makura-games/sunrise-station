using System.Numerics;
using Content.Shared._Sunrise.Confusion;

// ReSharper disable once CheckNamespace
namespace Content.Shared.Movement.Systems;

public abstract partial class SharedMoverController
{
    private Vector2 ModifySunriseMovementInput(EntityUid uid, Vector2 movement, float speed)
    {
        var ev = new ConfusionMovementInputEvent(movement, speed);
        RaiseLocalEvent(uid, ref ev);
        return ev.Movement;
    }
}
