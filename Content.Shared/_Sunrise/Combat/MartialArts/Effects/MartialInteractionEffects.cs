using Content.Shared._Sunrise.Combat.MartialArts.Conditions;

namespace Content.Shared._Sunrise.Combat.MartialArts.Effects;

public sealed partial class MartialSetGrabStage : MartialEffect
{
    /// <summary>Усиление собственного захвата до Hard или Suffocate через штатные проверки.</summary>
    [DataField(required: true)] public SunriseGrabStage Stage;
}

/// <summary>Бросок от исполнителя или по его взгляду через штатный боевой адаптер.</summary>
public sealed partial class MartialThrow : MartialEffect
{
    /// <summary>Предельная дальность в тайлах до поправки массы.</summary>
    [DataField(required: true)] public float Distance;
    /// <summary>Скорость броска в тайлах в секунду.</summary>
    [DataField(required: true)] public float Speed;
    /// <summary>Требовать собственный захват стадии Hard или выше; успешный бросок разрывает его.</summary>
    [DataField] public bool RequireGrab = true;
    /// <summary>Однократно учесть массу штатной системой броска.</summary>
    [DataField] public bool ScaleByMass;
    /// <summary>Использовать взгляд вместо направления от исполнителя к цели.</summary>
    [DataField] public bool AlongFacing;
}

/// <summary>Переводит участника на ходьбу до следующего штатного ввода режима движения.</summary>
public sealed partial class MartialStopSprint : MartialEffect;

/// <summary>Выбивает реальный предмет из активной руки указанного участника.</summary>
public sealed partial class MartialDropItem : MartialEffect;

public sealed partial class MartialTransferItem : MartialEffect
{
    /// <summary>Получатель предмета активной руки; при позднем отказе подбора предмет остаётся на полу.</summary>
    [DataField] public MartialSubject Recipient = MartialSubject.User;
}
