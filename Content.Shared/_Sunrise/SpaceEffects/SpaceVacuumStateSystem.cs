namespace Content.Shared._Sunrise.SpaceEffects;

/// <summary>
/// Общая система синхронизации состояния вакуума, стадий охлаждения и эффектов скафандра.
/// </summary>
public sealed partial class SpaceVacuumStateSystem : EntitySystem
{
    // Общая часть системы вакуума: синхронизация состояния, стадий и множителей.

    /// <summary>
    /// Пытается применить новое состояние вакуума, стадии охлаждения, дыхания и множителей эффектов.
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
    /// Обновляет сетевые поля компонента состояния вакуума при их изменении.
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

        component.InVacuum = inVacuum;
        component.FreezeStage = freezeStage;
        component.IsBreathingInSuit = isBreathingInSuit;
        component.EffectMultiplier = effectMultiplier;
        component.AudioEffectMultiplier = audioMultiplier;
        Dirty(uid, component);
    }
}
