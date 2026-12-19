namespace Content.Shared._Sunrise.Hands;

/// <summary>Попытка взять предмет отклонена контейнером свободной руки до события экипировки.</summary>
public readonly record struct HandInsertionRejectedEvent(EntityUid User);
