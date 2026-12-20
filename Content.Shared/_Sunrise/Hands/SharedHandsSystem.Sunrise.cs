namespace Content.Shared.Hands.EntitySystems;

public abstract partial class SharedHandsSystem
{
    private bool TryRemoveHeldItemSunrise(EntityUid user, EntityUid item)
    {
        var ev = new SunriseHandRemovalAttemptEvent(user);
        RaiseLocalEvent(item, ref ev);
        return !ev.Cancelled;
    }
}

/// <summary>
/// Фактическая попытка извлечения предмета из руки после проверок доступности.
/// </summary>
[ByRefEvent]
public record struct SunriseHandRemovalAttemptEvent(EntityUid User, bool Cancelled = false);
