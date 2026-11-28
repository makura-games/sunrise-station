namespace Content.Shared._Sunrise.Lathe;

/// <summary>
/// Сообщает об изменении активности производства, не требуя повторных подписок на жизненный цикл компонента.
/// </summary>
[ByRefEvent]
public readonly record struct LatheProductionStateChangedEvent(bool Producing);
