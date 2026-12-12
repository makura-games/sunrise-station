// ReSharper disable once CheckNamespace
namespace Content.Client.Body;

/// <summary>
/// Поднимается на сущности после обновления слоёв маркировок и применения их визуальных эффектов.
/// </summary>
[ByRefEvent]
public readonly record struct MarkingsUpdatedEvent;
