namespace Content.Shared._Sunrise.Effects;

/// <summary>Уведомляет о выполненном штатном ЭМИ-триггере.</summary>
[ByRefEvent]
public readonly record struct EmpOnTriggerCompletedEvent(EntityUid Target, float Range);
