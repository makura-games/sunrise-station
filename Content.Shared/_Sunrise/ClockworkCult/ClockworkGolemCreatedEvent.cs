namespace Content.Shared._Sunrise.ClockworkCult;

/// <summary>Передаёт серверу выбор владельца созданного осколком голема.</summary>
public sealed class ClockworkGolemCreatedEvent(EntityUid golem, EntityUid mind) : EntityEventArgs
{
    public readonly EntityUid Golem = golem;
    public readonly EntityUid Mind = mind;
    public bool Success;
}
