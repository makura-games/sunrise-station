namespace Content.Shared._Sunrise.EntityEffects;

/// <summary>Позволяет ограничить выборку целей штатного EntityEffectMelee, не меняя список попаданий самого оружия.</summary>
[ByRefEvent]
public record struct MeleeEffectTargetsEvent(IReadOnlyList<EntityUid> Targets, EntityUid User, bool IsHit)
{
    public bool Cancelled;
}

/// <summary>Уведомляет оружие после применения штатных эффектов к выбранным целям.</summary>
[ByRefEvent]
public readonly record struct MeleeEffectsAppliedEvent(EntityUid User, int TargetCount);
