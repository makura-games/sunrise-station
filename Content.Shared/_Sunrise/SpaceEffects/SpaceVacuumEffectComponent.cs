using Robust.Shared.Audio;
using Robust.Shared.GameStates;

namespace Content.Shared._Sunrise.SpaceEffects;

/// <summary>
/// Компонент, отслеживающий нахождение сущности в вакууме, стадии замерзания и параметры штрафов и эффектов.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(true)]
public sealed partial class SpaceVacuumEffectComponent : Component
{
    // Сетевой компонент состояния вакуума, стадий переохлаждения и звуковых эффектов скафандра.

    /// <summary>
    /// Находится ли сущность в зоне низкого давления в данный момент.
    /// </summary>
    [DataField, AutoNetworkedField]
    public bool InVacuum;

    /// <summary>
    /// Текущая стадия замерзания (0 — нет, 1 — лёгкая, 2 — средняя, 3 — сильная).
    /// </summary>
    [DataField, AutoNetworkedField]
    public int FreezeStage;

    /// <summary>
    /// Относительный прогресс (0.0 .. 1.0) перехода к следующей (или предыдущей при отогреве) стадии.
    /// </summary>
    [DataField]
    public float StageProgress;

    /// <summary>
    /// Накопленный таймер для периодического снижения температуры тела.
    /// </summary>
    public float CoolingAccumulator;

    /// <summary>
    /// Надет ли на сущность скафандр со шлемом и подключён ли рабочий баллон с дыхательной смесью.
    /// </summary>
    [DataField, AutoNetworkedField]
    public bool IsBreathingInSuit;

    /// <summary>
    /// Текущий множитель интенсивности визуального эффекта вакуума.
    /// </summary>
    [DataField, AutoNetworkedField]
    public float EffectMultiplier;

    /// <summary>
    /// Текущий множитель звуковой окклюзии в вакууме.
    /// </summary>
    [DataField, AutoNetworkedField]
    public float AudioEffectMultiplier = 1f;

    /// <summary>
    /// Множитель визуального эффекта при наличии полноценного скафандра и шлема.
    /// </summary>
    [DataField]
    public float FullSuitEffectMultiplier = 0f;

    /// <summary>
    /// Множитель визуального эффекта при ношении облегчённого EVA-скафандра (отключён по балансу).
    /// </summary>
    [DataField]
    public float WeakSuitEffectMultiplier = 0f;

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
    /// Время (в секундах) до наступления 1-й стадии замерзания без скафандра.
    /// </summary>
    [DataField]
    public float StageOneDuration = 5f;

    /// <summary>
    /// Длительность (в секундах) перехода от 1-й ко 2-й стадии замерзания без скафандра.
    /// </summary>
    [DataField]
    public float StageTwoDuration = 10f;

    /// <summary>
    /// Длительность (в секундах) перехода от 2-й к 3-й стадии замерзания без скафандра.
    /// </summary>
    [DataField]
    public float StageThreeDuration = 5f;

    /// <summary>
    /// Время (в секундах) до наступления 1-й стадии замерзания в облегчённом скафандре EVA.
    /// </summary>
    [DataField]
    public float WeakSuitStageOneDuration = 20f;

    /// <summary>
    /// Длительность (в секундах) перехода от 1-й ко 2-й стадии замерзания в облегчённом скафандре EVA.
    /// </summary>
    [DataField]
    public float WeakSuitStageTwoDuration = 30f;

    /// <summary>
    /// Длительность (в секундах) перехода от 2-й к 3-й стадии замерзания в облегчённом скафандре EVA.
    /// </summary>
    [DataField]
    public float WeakSuitStageThreeDuration = 20f;

    /// <summary>
    /// Время (в секундах) полного отогрева с максимальной стадии до 0 при возврате в атмосферу.
    /// </summary>
    [DataField]
    public float WarmupDuration = 12f;

    /// <summary>
    /// Множитель скорости (ходьба и бег) на 1-й стадии замерзания.
    /// </summary>
    [DataField]
    public float StageOneSpeedModifier = 0.85f;

    /// <summary>
    /// Множитель скорости (ходьба и бег) на 2-й стадии замерзания.
    /// </summary>
    [DataField]
    public float StageTwoSpeedModifier = 0.70f;

    /// <summary>
    /// Множитель скорости (ходьба и бег) на 3-й стадии замерзания.
    /// </summary>
    [DataField]
    public float StageThreeSpeedModifier = 0.55f;

    /// <summary>
    /// Интервал снижения температуры тела на 1-й стадии замерзания (в секундах).
    /// </summary>
    [DataField]
    public float StageOneCoolingInterval = 3f;

    /// <summary>
    /// Интервал снижения температуры тела на 2-й стадии замерзания (в секундах).
    /// </summary>
    [DataField]
    public float StageTwoCoolingInterval = 2f;

    /// <summary>
    /// Интервал снижения температуры тела на 3-й стадии замерзания (в секундах).
    /// </summary>
    [DataField]
    public float StageThreeCoolingInterval = 1f;

    /// <summary>
    /// Снижение температуры тела (в Кельвинах) за тик на 1-й стадии замерзания.
    /// </summary>
    [DataField]
    public float StageOneTempDrop = 4.5f;

    /// <summary>
    /// Снижение температуры тела (в Кельвинах) за тик на 2-й стадии замерзания.
    /// </summary>
    [DataField]
    public float StageTwoTempDrop = 7.5f;

    /// <summary>
    /// Снижение температуры тела (в Кельвинах) за тик на 3-й стадии замерзания.
    /// </summary>
    [DataField]
    public float StageThreeTempDrop = 11.0f;

    /// <summary>
    /// Минимальная температура тела (в Кельвинах), ниже которой охлаждение от вакуума не опускает.
    /// </summary>
    [DataField]
    public float MinBodyTemperature = 220f;

    /// <summary>
    /// Добавочная окклюзия OpenAL (срез высоких частот) в вакууме.
    /// </summary>
    [DataField]
    public float VacuumOcclusion = 5.5f;

    /// <summary>
    /// Звук резкого падения давления при переходе из атмосферы в вакуум.
    /// </summary>
    [DataField]
    public SoundSpecifier VacuumEnterSound = new SoundPathSpecifier("/Audio/Effects/Footsteps/largethud.ogg")
    {
        Params = AudioParams.Default
            .WithVolume(-5.8f)
            .WithPitchScale(0.30f)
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
            .WithVolume(-15f)
            .WithPitchScale(0.35f)
    };

    /// <summary>
    /// Частота обновления проверки атмосферы и расчёта холода (в секундах).
    /// </summary>
    [DataField]
    public float UpdateInterval = 0.5f;

    /// <summary>
    /// Накопленное время до следующей проверки.
    /// </summary>
    public float Accumulator;
}
