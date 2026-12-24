using Robust.Shared.GameStates;

namespace Content.Shared._Sunrise.SpaceEffects;

/// <summary>
/// Общая система синхронизации сетевого состояния эффектов вакуума.
/// </summary>
public sealed partial class SpaceVacuumStateSystem : EntitySystem
{
    /// <summary>
    /// Обновляет сетевые поля состояния вакуума и помечает компонент для синхронизации, если значения изменились.
    /// </summary>
    public void TrySetVacuumState(
        EntityUid uid,
        SpaceVacuumEffectComponent comp,
        bool inVacuum,
        float vacuumIntensity,
        bool isBreathingInSuit,
        float effectMultiplier,
        float audioEffectMultiplier)
    {
        if (comp.InVacuum == inVacuum &&
            MathF.Abs(comp.VacuumIntensity - vacuumIntensity) < 0.001f &&
            comp.IsBreathingInSuit == isBreathingInSuit &&
            MathF.Abs(comp.EffectMultiplier - effectMultiplier) < 0.001f &&
            MathF.Abs(comp.AudioEffectMultiplier - audioEffectMultiplier) < 0.001f)
        {
            return;
        }

        comp.InVacuum = inVacuum;
        comp.VacuumIntensity = vacuumIntensity;
        comp.IsBreathingInSuit = isBreathingInSuit;
        comp.EffectMultiplier = effectMultiplier;
        comp.AudioEffectMultiplier = audioEffectMultiplier;

        Dirty(uid, comp);
    }
}
