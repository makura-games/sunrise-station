namespace Content.Shared._Sunrise.FactionEquipment;

/// <summary>
/// Event raised to ignite a hostile user violating faction equipment access.
/// </summary>
public sealed class IgniteFactionEquipmentHostileEvent : EntityEventArgs
{
    public EntityUid User { get; }
    public float FireStacks { get; }
    public EntityUid Source { get; }

    public IgniteFactionEquipmentHostileEvent(EntityUid user, float fireStacks, EntityUid source)
    {
        User = user;
        FireStacks = fireStacks;
        Source = source;
    }
}
