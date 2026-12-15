using Content.Shared.Movement.Systems;

namespace Content.Shared._Sunrise.SpaceEffects;

/// <summary>
/// Общая система применения штрафа скорости в вакууме и синхронизации состояния эффектов.
/// </summary>
public sealed partial class SpaceVacuumSlowdownSystem : EntitySystem
{
    [Dependency] private MovementSpeedModifierSystem _movementSpeed = default!;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<SpaceVacuumEffectComponent, RefreshMovementSpeedModifiersEvent>(OnRefreshMovementSpeed);
    }

    private void OnRefreshMovementSpeed(EntityUid uid, SpaceVacuumEffectComponent component, RefreshMovementSpeedModifiersEvent args)
    {
        if (!component.IsSlowed)
            return;

        args.ModifySpeed(component.WalkSpeedModifier, component.SprintSpeedModifier);
    }

    /// <summary>
    /// Пытается применить новое состояние вакуума, замедления и множителей эффектов.
    /// </summary>
    /// <returns>True, если состояние успешно обновлено.</returns>
    public bool TrySetVacuumState(
        EntityUid uid,
        SpaceVacuumEffectComponent component,
        bool inVacuum,
        bool isSlowed,
        float effectMultiplier,
        float audioMultiplier)
    {
        if (!CanSetVacuumState(uid, component))
            return false;

        DoSetVacuumState(uid, component, inVacuum, isSlowed, effectMultiplier, audioMultiplier);
        return true;
    }

    /// <summary>
    /// Проверяет, можно ли обновить состояние вакуума для сущности.
    /// </summary>
    /// <returns>True, если сущность существует и не удаляется.</returns>
    public bool CanSetVacuumState(EntityUid uid, SpaceVacuumEffectComponent component)
    {
        return !TerminatingOrDeleted(uid);
    }

    /// <summary>
    /// Обновляет сетевые поля компонента и при необходимости пересчитывает скорость движения.
    /// </summary>
    public void DoSetVacuumState(
        EntityUid uid,
        SpaceVacuumEffectComponent component,
        bool inVacuum,
        bool isSlowed,
        float effectMultiplier,
        float audioMultiplier)
    {
        if (component.InVacuum == inVacuum &&
            component.IsSlowed == isSlowed &&
            MathHelper.CloseTo(component.EffectMultiplier, effectMultiplier) &&
            MathHelper.CloseTo(component.AudioEffectMultiplier, audioMultiplier))
            return;

        var speedChanged = component.IsSlowed != isSlowed;
        component.InVacuum = inVacuum;
        component.IsSlowed = isSlowed;
        component.EffectMultiplier = effectMultiplier;
        component.AudioEffectMultiplier = audioMultiplier;
        Dirty(uid, component);

        if (speedChanged)
            _movementSpeed.RefreshMovementSpeedModifiers(uid);
    }
}
