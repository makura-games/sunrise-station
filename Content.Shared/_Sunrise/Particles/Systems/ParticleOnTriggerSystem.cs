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
        if (TryPlayOrchestras(ent, target, args.User, args.Predicted))
            args.Handled = true;
    }

    /// <summary>
    /// Запускает допустимые оркестры триггера. Возвращает успех, если принят хотя бы один запуск.
    /// </summary>
    public bool TryPlayOrchestras(
        Entity<ParticleOnTriggerComponent> ent,
        EntityUid target,
        EntityUid? user,
        bool predicted)
    {
        if (TerminatingOrDeleted(target))
            return false;

        var coordinates = _transform.GetMapCoordinates(target);
        var directionTarget = target == ent.Owner
            ? user
            : ent.Owner;
        var predictedBy = predicted ? user : null;
        var played = false;
        for (var index = 0; index < ent.Comp.Orchestras.Count; index++)
        {
            // Индекс сохраняется, даже если предыдущий запуск был отклонён.
            played |= _orchestra.PlayPredicted(
                ent.Comp.Orchestras[index],
                target,
                predictedBy,
                directionTarget,
                coordinates: coordinates,
                predictionKey: index);
        }

        return played;
    }
}
