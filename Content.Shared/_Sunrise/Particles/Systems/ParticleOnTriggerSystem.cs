using Content.Shared.Trigger;
using Content.Shared._Sunrise.Particles.Components;

namespace Content.Shared._Sunrise.Particles.Systems;

/// <summary>
/// Проигрывает одноразовые оркестры частиц по триггеру с учётом предсказания.
/// </summary>
public sealed partial class ParticleOnTriggerSystem : XOnTriggerSystem<ParticleOnTriggerComponent>
{
    [Dependency] private SharedParticleOrchestraSystem _orchestra = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    protected override void OnTrigger(
        Entity<ParticleOnTriggerComponent> ent,
        EntityUid target,
        ref TriggerEvent args)
    {
        var coordinates = _transform.GetMapCoordinates(target);
        var directionTarget = target == ent.Owner
            ? args.User
            : ent.Owner;
        var predictedBy = args.Predicted
            ? args.User
            : null;

        foreach (var specifier in ent.Comp.Orchestras)
        {
            _orchestra.PlayPredicted(specifier, target, predictedBy, directionTarget, coordinates: coordinates);
        }

        args.Handled = true;
    }
}
