using Content.Shared.Emp;
using Content.Shared.Trigger.Components.Effects;

namespace Content.Shared.Trigger.Systems;

public sealed partial class EmpOnTriggerSystem : XOnTriggerSystem<EmpOnTriggerComponent>
{
    [Dependency] private SharedEmpSystem _emp = default!;

    protected override void OnTrigger(Entity<EmpOnTriggerComponent> ent, EntityUid target, ref TriggerEvent args)
    {
        _emp.EmpPulse(Transform(target).Coordinates, ent.Comp.Range, ent.Comp.EnergyConsumption, ent.Comp.DisableDuration, args.User, predicted: args.Predicted);
        // Sunrise added start - сообщаем о выполненном импульсе с уже разрешённой целью
        var completed = new Content.Shared._Sunrise.Effects.EmpOnTriggerCompletedEvent(target, ent.Comp.Range);
        RaiseLocalEvent(ref completed);
        // Sunrise added end
        args.Handled = true;
    }
}
