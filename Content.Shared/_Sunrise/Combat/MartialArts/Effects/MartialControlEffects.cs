using Robust.Shared.Prototypes;

namespace Content.Shared._Sunrise.Combat.MartialArts.Effects;

/// <summary>Контроль с длительностью в секундах и обновлением либо сложением времени.</summary>
public abstract partial class MartialTimedEffect : MartialEffect
{
    /// <summary>Длительность контроля в секундах.</summary>
    [DataField(required: true)] public float Duration;
    /// <summary>Обновлять оставшееся время вместо прибавления.</summary>
    [DataField] public bool Refresh = true;
}

public sealed partial class MartialStun : MartialTimedEffect;
public sealed partial class MartialParalyze : MartialTimedEffect;
public sealed partial class MartialSleep : MartialTimedEffect;
public sealed partial class MartialStand : MartialEffect;

public sealed partial class MartialApplyStatus : MartialTimedEffect
{
    /// <summary>Статус, принадлежащий этой школе и исполнителю.</summary>
    [DataField(required: true)] public EntProtoId Status;
}

public sealed partial class MartialRemoveStatus : MartialEffect
{
    /// <summary>Удаляется только статус, наложенный этой школой этого исполнителя.</summary>
    [DataField(required: true)] public EntProtoId Status;
}
