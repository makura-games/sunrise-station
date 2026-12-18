using Robust.Shared.Audio;
using Robust.Shared.GameStates;

namespace Content.Shared._Sunrise.SpaceEffects;

/// <summary>
/// Сетевой компонент состояния вакуума, визуального размытия и звуковых эффектов скафандра.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(true)]
public sealed partial class SpaceVacuumEffectComponent : Component
{
    /// <summary>
    /// Находится ли сущность в зоне пониженного давления (ниже порога начала эффектов).
    /// </summary>
    [DataField, AutoNetworkedField]
    public bool InVacuum;

    /// <summary>
    /// Нормализованная интенсивность вакуума от 0.0 (при 60 кПа и выше) до 1.0 (при 0 кПа).
    /// </summary>
    [DataField, AutoNetworkedField]
    public float VacuumIntensity;

    /// <summary>
    /// Надет ли на сущность скафандр со шлемом и подключён ли рабочий баллон с дыхательной смесью.
    /// </summary>
    [DataField, AutoNetworkedField]
    public bool IsBreathingInSuit;

    /// <summary>
    /// Текущий множитель интенсивности визуального эффекта вакуума (с учётом защиты и давления).
    /// </summary>
    [DataField, AutoNetworkedField]
    public float EffectMultiplier;

    /// <summary>
    /// Текущий множитель звуковой окклюзии в вакууме (с учётом защиты и давления).
    /// </summary>
    [DataField, AutoNetworkedField]
    public float AudioEffectMultiplier;

    /// <summary>
    /// Давление (в кПа), ниже которого начинают плавно проявляться эффекты вакуума.
    /// </summary>
    [DataField]
    public float EffectStartPressure = 60f;

    /// <summary>
    /// Максимальный множитель визуального эффекта при наличии полноценного скафандра и шлема (на 0 кПа).
    /// </summary>
    [DataField]
    public float FullSuitEffectMultiplier = 0f;

    /// <summary>
    /// Максимальный множитель визуального эффекта при ношении облегчённого EVA-скафандра (на 0 кПа).
    /// </summary>
    [DataField]
    public float WeakSuitEffectMultiplier = 0f;

    /// <summary>
    /// Максимальный множитель визуального эффекта при отсутствии герметичного скафандра или шлема (на 0 кПа).
    /// </summary>
    [DataField]
    public float UnprotectedEffectMultiplier = 2f;

    /// <summary>
    /// Максимальный множитель звуковой окклюзии при наличии полноценного скафандра и шлема (на 0 кПа).
    /// </summary>
    [DataField]
    public float FullSuitAudioMultiplier = 1.15f;

    /// <summary>
    /// Максимальный множитель звуковой окклюзии при ношении облегчённого EVA-скафандра (на 0 кПа).
    /// </summary>
    [DataField]
    public float WeakSuitAudioMultiplier = 1.08f;

    /// <summary>
    /// Максимальный множитель звуковой окклюзии без скафандра (на 0 кПа).
    /// </summary>
    [DataField]
    public float UnprotectedAudioMultiplier = 1f;

    /// <summary>
    /// Добавочная окклюзия OpenAL (срез высоких частот) на 0 кПа при множителе 1.0.
    /// </summary>
    [DataField]
    public float VacuumOcclusion = 5.5f;

    /// <summary>
    /// Звук падения давления при пересечении порога пониженного давления.
    /// </summary>
    [DataField]
    public SoundSpecifier VacuumEnterSound = new SoundPathSpecifier("/Audio/Effects/Footsteps/largethud.ogg")
    {
        Params = AudioParams.Default
            .WithVolume(-5.0f)
            .WithPitchScale(0.22f)
    };

    /// <summary>
    /// Интервал проигрывания звука дыхания в шлеме (в секундах).
    /// </summary>
    [DataField]
    public float SuitBreathingInterval = 4f;

    /// <summary>
    /// Звук дыхания через шлем скафандра при подключённом баллоне.
    /// </summary>
    [DataField]
    public SoundSpecifier SuitBreathingSound = new SoundPathSpecifier("/Audio/_Sunrise/Effects/Breathing/suitbreathing.ogg")
    {
        Params = AudioParams.Default
            .WithVolume(-14f)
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
