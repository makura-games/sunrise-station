namespace Content.Server._Sunrise.GameTicking.Events;

/// <summary>
/// Рассылается перед тем, как режим добавит свои правила: при подготовке раунда и для каждого запасного режима.
/// Режим в этот момент ещё можно сменить.
/// </summary>
[ByRefEvent]
public record struct BeforeGamePresetRulesAddedEvent;
