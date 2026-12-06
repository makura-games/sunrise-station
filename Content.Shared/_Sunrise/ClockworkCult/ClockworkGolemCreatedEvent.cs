namespace Content.Shared._Sunrise.ClockworkCult;

/// <summary>Передаёт серверу исходное тело и выбор владельца созданного осколком голема.</summary>
public sealed class ClockworkGolemCreatedEvent(EntityUid golem, EntityUid? mind, EntityUid sourceBody) : EntityEventArgs
{
    public readonly EntityUid Golem = golem;
    public readonly EntityUid? Mind = mind;
    public readonly EntityUid SourceBody = sourceBody;
    public bool Success;
}
