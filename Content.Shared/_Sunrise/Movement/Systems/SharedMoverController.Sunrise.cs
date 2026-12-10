using System.Numerics;
using Content.Shared._Sunrise.Confusion;
using Content.Shared.Movement.Components;

// ReSharper disable once CheckNamespace
namespace Content.Shared.Movement.Systems;

public abstract partial class SharedMoverController
{
    private Vector2 ModifySunriseMovementInput(InputMoverComponent mover, Vector2 movement, float speed)
    {
        var ev = new ConfusionMovementInputEvent(movement, speed);
        RaiseLocalEvent(mover.Owner, ref ev);
        return ev.Movement;
    }
}
