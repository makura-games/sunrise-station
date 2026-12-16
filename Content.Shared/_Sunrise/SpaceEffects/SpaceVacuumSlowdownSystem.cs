using Content.Shared.Movement.Systems;

namespace Content.Shared._Sunrise.SpaceEffects;

/// <summary>
/// Общая система применения стадийного замедления от холода в вакууме и синхронизации состояния эффектов.
/// </summary>
public sealed partial class SpaceVacuumSlowdownSystem : EntitySystem
{
    /// <summary>
    /// Общая часть системы эффектов вакуума и трёх стадий переохлаждения.
    /// </summary>
    [Dependency] private MovementSpeedModifierSystem _movementSpeed = default!;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<SpaceVacuumEffectComponent, RefreshMovementSpeedModifiersEvent>(OnRefreshMovementSpeed);
    }

    private void OnRefreshMovementSpeed(Entity<SpaceVacuumEffectComponent> ent, ref RefreshMovementSpeedModifiersEvent args)
    {
        var modifier = ent.Comp.FreezeStage switch
        {
            1 => ent.Comp.StageOneSpeedModifier,
            2 => ent.Comp.StageTwoSpeedModifier,
            >= 3 => ent.Comp.StageThreeSpeedModifier,
            _ => 1f
        };

        if (MathHelper.CloseTo(modifier, 1f))
            return;

        args.ModifySpeed(modifier, modifier);
    }

    /// <summary>
    /// Пытается применить новое состояние вакуума, стадии замерзания, дыхания и множителей эффектов.
    /// </summary>
    /// <returns>True, если состояние успешно обновлено.</returns>
    public bool TrySetVacuumState(
        EntityUid uid,
        SpaceVacuumEffectComponent component,
        bool inVacuum,
        int freezeStage,
        bool isBreathingInSuit,
        float effectMultiplier,
        float audioMultiplier)
    {
        if (!CanSetVacuumState(uid, component))
            return false;

        DoSetVacuumState(uid, component, inVacuum, freezeStage, isBreathingInSuit, effectMultiplier, audioMultiplier);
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
    /// Обновляет сетевые поля компонента и пересчитывает скорость при смене стадии замерзания.
    /// </summary>
    public void DoSetVacuumState(
        EntityUid uid,
        SpaceVacuumEffectComponent component,
        bool inVacuum,
        int freezeStage,
        bool isBreathingInSuit,
        float effectMultiplier,
        float audioMultiplier)
    {
        freezeStage = Math.Clamp(freezeStage, 0, 3);

        if (component.InVacuum == inVacuum &&
            component.FreezeStage == freezeStage &&
            component.IsBreathingInSuit == isBreathingInSuit &&
            MathHelper.CloseTo(component.EffectMultiplier, effectMultiplier, 0.01f) &&
            MathHelper.CloseTo(component.AudioEffectMultiplier, audioMultiplier, 0.01f))
            return;

        var stageChanged = component.FreezeStage != freezeStage;
        component.InVacuum = inVacuum;
        component.FreezeStage = freezeStage;
        component.IsBreathingInSuit = isBreathingInSuit;
        component.EffectMultiplier = effectMultiplier;
        component.AudioEffectMultiplier = audioMultiplier;
        Dirty(uid, component);

        if (stageChanged)
            _movementSpeed.RefreshMovementSpeedModifiers(uid);
    }
}
