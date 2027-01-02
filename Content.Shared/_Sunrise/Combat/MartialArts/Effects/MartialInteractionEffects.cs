using Content.Shared.EntityEffects;

namespace Content.Shared._Sunrise.Combat.MartialArts.Effects;

public sealed partial class MartialSetGrabStage : EntityEffectBase<MartialSetGrabStage>
{
    /// <summary>Усиление собственного захвата до Hard или Suffocate через штатные проверки.</summary>
    [DataField(required: true)] public SunriseGrabStage Stage;
}

/// <summary>Бросок от исполнителя или по его взгляду через штатный боевой адаптер.</summary>
public sealed partial class MartialThrow : EntityEffectBase<MartialThrow>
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

/// <summary>Освобождает цель из захвата.</summary>
public sealed partial class MartialReleaseGrab : EntityEffectBase<MartialReleaseGrab>
{
    /// <summary>Разрешить приём без захвата, отпуская цель только при его наличии.</summary>
    [DataField] public bool Optional;
    /// <summary>Разрешить срыв захвата, даже если цель перехватил другой боец.</summary>
    [DataField] public bool AnyHolder;
}
