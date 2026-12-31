using Content.Shared.EntityConditions;
using Robust.Shared.Audio;
using Content.Shared._Sunrise.Combat.MartialArts.Prototypes;
using Robust.Shared.Prototypes;

namespace Content.Shared._Sunrise.Combat.MartialArts.Components;

public enum MartialUpgradePolicy : byte { Reject, UpgradeRestricted }
public enum MartialProgressScope : byte { ReaderAndBook, Book, Reader }

[RegisterComponent]
public sealed partial class SunriseTeachMartialArtComponent : Component
{
    /// <summary>Стиль, который изучит читатель.</summary>
    [DataField(required: true)] public ProtoId<MartialArtPrototype> Style;
    /// <summary>Оставшееся число успешных обучений.</summary>
    [DataField] public int Uses = 1;
    /// <summary>Количество чтений для завершения обучения.</summary>
    [DataField] public int LearningSteps = 1;
    /// <summary>Минимальная пауза между этапами в секундах.</summary>
    [DataField] public int StepDelayMin;
    /// <summary>Максимальная пауза между этапами в секундах.</summary>
    [DataField] public int StepDelayMax;
    /// <summary>Длительность одного чтения в секундах.</summary>
    [DataField] public float DoAfter = 2f;
    /// <summary>Прерывать чтение при движении.</summary>
    [DataField] public bool InterruptOnMove = true;
    /// <summary>Прерывать чтение при получении урона.</summary>
    [DataField] public bool InterruptOnDamage = true;
    /// <summary>Расходовать учебник после последнего успешного обучения.</summary>
    [DataField] public bool ConsumeOnSuccess = true;
    /// <summary>Что появится на месте израсходованного учебника.</summary>
    [DataField] public EntProtoId? Remains;
    /// <summary>Звук успешного завершения обучения.</summary>
    [DataField] public SoundSpecifier? SuccessSound;
    /// <summary>Сообщение об изучении стиля. Пустое значение отключает его.</summary>
    [DataField] public LocId? Popup = "sunrise-martial-learned";
    /// <summary>Где хранится прогресс между чтениями.</summary>
    [DataField] public MartialProgressScope ProgressScope = MartialProgressScope.ReaderAndBook;
    /// <summary>Общий курс для нескольких учебников при хранении прогресса у читателя.</summary>
    [DataField] public string? ProgressGroup;
    /// <summary>Условия начала и завершения чтения, проверяемые на читателе.</summary>
    [DataField] public EntityCondition[] Conditions = [];
    /// <summary>Даёт читателю только ограниченное знание школы.</summary>
    [DataField] public bool Restricted;
    /// <summary>Разрешает ли учебник дополнить ограниченное знание до полного.</summary>
    [DataField] public MartialUpgradePolicy UpgradePolicy = MartialUpgradePolicy.UpgradeRestricted;

    /// <summary>Общий прогресс книги для всех читателей.</summary>
    public MartialProgress SharedProgress;
    /// <summary>Индивидуальный прогресс каждого читателя этой книги.</summary>
    public readonly Dictionary<EntityUid, MartialProgress> Readers = [];
}

public readonly record struct MartialProgress(int Steps, TimeSpan ReadyAt);
