namespace Content.Shared._Sunrise.FactionEquipment;

/// <summary>
/// Событие поджигания врага, нарушившего доступ к фракционной экипировке.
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
