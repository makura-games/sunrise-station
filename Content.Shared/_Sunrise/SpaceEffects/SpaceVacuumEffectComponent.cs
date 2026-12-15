using Robust.Shared.Audio;
using Robust.Shared.GameStates;

namespace Content.Shared._Sunrise.SpaceEffects;

/// <summary>
/// Компонент, отслеживающий нахождение сущности в вакууме и параметры штрафа скорости и эффектов.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(true)]
public sealed partial class SpaceVacuumEffectComponent : Component
{
    /// <summary>
    /// Находится ли сущность в зоне низкого давления в данный момент.
    /// </summary>
    [DataField, AutoNetworkedField]
    public bool InVacuum;

    /// <summary>
    /// Применяется ли штраф к скорости передвижения.
    /// </summary>
    [DataField, AutoNetworkedField]
    public bool IsSlowed;

    /// <summary>
    /// Текущий множитель интенсивности визуального эффекта вакуума
    /// (0.0 — полный скафандр, 1.4 — EVA, 2.0 — без защиты).
    /// </summary>
    [DataField, AutoNetworkedField]
    public float EffectMultiplier;

    /// <summary>
    /// Текущий множитель звуковой окклюзии в вакууме.
    /// </summary>
    [DataField, AutoNetworkedField]
    public float AudioEffectMultiplier = 1f;

    /// <summary>
    /// Множитель визуального эффекта при наличии полноценного скафандра и шлема (полностью отсутствует).
    /// </summary>
    [DataField]
    public float FullSuitEffectMultiplier = 0f;

    /// <summary>
    /// Множитель визуального эффекта при ношении облегчённого EVA-скафандра.
    /// </summary>
    [DataField]
    public float WeakSuitEffectMultiplier = 1.4f;

    /// <summary>
    /// Множитель визуального эффекта при отсутствии герметичного скафандра или шлема.
    /// </summary>
    [DataField]
    public float UnprotectedEffectMultiplier = 2f;

    /// <summary>
    /// Множитель звуковой окклюзии при наличии полноценного скафандра и шлема.
    /// </summary>
    [DataField]
    public float FullSuitAudioMultiplier = 1.15f;

    /// <summary>
    /// Множитель звуковой окклюзии при ношении облегчённого EVA-скафандра.
    /// </summary>
    [DataField]
    public float WeakSuitAudioMultiplier = 1.08f;

    /// <summary>
    /// Множитель звуковой окклюзии без скафандра.
    /// </summary>
    [DataField]
    public float UnprotectedAudioMultiplier = 1f;

    /// <summary>
    /// Порог давления (в кПа), ниже которого среда считается вакуумом.
    /// </summary>
    [DataField]
    public float VacuumPressureThreshold = 5f;

    /// <summary>
    /// Множитель скорости ходьбы в вакууме без полноценного скафандра.
    /// </summary>
    [DataField]
    public float WalkSpeedModifier = 0.65f;

    /// <summary>
    /// Множитель скорости бега в вакууме без полноценного скафандра.
    /// </summary>
    [DataField]
    public float SprintSpeedModifier = 0.65f;

    /// <summary>
    /// Добавочная окклюзия OpenAL (срез высоких частот «как из-за стены») в вакууме.
    /// </summary>
    [DataField]
    public float VacuumOcclusion = 2.4f;

    /// <summary>
    /// Звук резкого падения давления при переходе из атмосферы в вакуум.
    /// </summary>
    [DataField]
    public SoundSpecifier VacuumEnterSound = new SoundPathSpecifier("/Audio/Effects/Footsteps/largethud.ogg")
    {
        Params = AudioParams.Default
            .WithVolume(-5.35f)
            .WithPitchScale(0.35f)
    };

    /// <summary>
    /// Частота обновления проверки атмосферы (в секундах).
    /// </summary>
    [DataField]
    public float UpdateInterval = 0.5f;

    /// <summary>
    /// Накопленное время до следующей проверки.
    /// </summary>
    public float Accumulator;
}
