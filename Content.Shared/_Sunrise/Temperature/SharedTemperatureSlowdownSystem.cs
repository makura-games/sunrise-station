using Content.Shared.Movement.Systems;

namespace Content.Shared._Sunrise.Temperature;

/// <summary>
/// Общая система применения модификатора скорости передвижения при переохлаждении тела.
/// </summary>
public sealed partial class SharedTemperatureSlowdownSystem : EntitySystem
{
    /// <summary>
    /// Зависимость от системы модификаторов скорости передвижения.
    /// </summary>
    [Dependency] private MovementSpeedModifierSystem _movementSpeed = default!;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<TemperatureSlowdownComponent, RefreshMovementSpeedModifiersEvent>(OnRefreshMovementSpeed);
    }

    private void OnRefreshMovementSpeed(Entity<TemperatureSlowdownComponent> ent, ref RefreshMovementSpeedModifiersEvent args)
    {
        if (MathHelper.CloseTo(ent.Comp.CurrentSpeedModifier, 1f))
            return;

        args.ModifySpeed(ent.Comp.CurrentSpeedModifier, ent.Comp.CurrentSpeedModifier);
    }

    /// <summary>
    /// Вычисляет и применяет множитель скорости передвижения в зависимости от текущей температуры тела.
    /// </summary>
    public void UpdateSlowdownForTemperature(EntityUid uid, TemperatureSlowdownComponent component, float currentTemperature)
    {
        var modifier = currentTemperature switch
        {
            var t when t <= component.StageThreeTempThreshold => component.StageThreeSpeedModifier,
            var t when t <= component.StageTwoTempThreshold => component.StageTwoSpeedModifier,
            var t when t <= component.StageOneTempThreshold => component.StageOneSpeedModifier,
            _ => 1f
        };

        if (MathHelper.CloseTo(component.CurrentSpeedModifier, modifier, 0.001f))
            return;

        component.CurrentSpeedModifier = modifier;
        Dirty(uid, component);
        _movementSpeed.RefreshMovementSpeedModifiers(uid);
    }
}
