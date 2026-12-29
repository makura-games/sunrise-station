using System.Numerics;
using Content.Shared._Sunrise.Confusion;

// ReSharper disable once CheckNamespace
namespace Content.Shared.Movement.Systems;

public abstract partial class SharedMoverController
{
    [Dependency] private EntityQuery<ConfusedComponent> _confusedQuery = default!;

    private Vector2 ModifySunriseMovementInput(EntityUid uid, Vector2 movement, float speed)
    {
        // Метод вызывается каждый тик для каждого движущегося существа, а смятение бывает у единиц.
        if (!_confusedQuery.HasComp(uid))
            return movement;

        var ev = new ConfusionMovementInputEvent(movement, speed);
        RaiseLocalEvent(uid, ref ev);
        return ev.Movement;
    }
}
