using Content.Server._Sunrise.Movement.Carrying;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.Movement.Pulling.Systems;

#pragma warning disable IDE0130 // Пространство имён совпадает с расширяемым классом
namespace Content.Server.Salvage;

public sealed partial class FultonSystem
{
    [Dependency] private CarryingSystem _carrying = default!;
    [Dependency] private PullingSystem _pulling = default!;

    /// <summary>
    /// Забирает груз у того, кто его тащит или несёт. Иначе сцепка переживает прыжок и тянет к маяку обоих.
    /// </summary>
    private void Release(EntityUid uid)
    {
        if (TryComp<PullableComponent>(uid, out var pullable))
            _pulling.TryStopPull(uid, pullable);

        _carrying.TryDropCarriedByTarget(uid);
    }
}
