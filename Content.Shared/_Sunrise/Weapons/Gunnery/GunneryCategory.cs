using Robust.Shared.Serialization;

namespace Content.Shared._Starlight.Weapons.Gunnery;

/// <summary>Категория корабельного орудия для фильтра консоли.</summary>
[Serializable, NetSerializable]
public enum GunneryCategory : byte
{
    Unknown,
    Energy,
    Rocket,
    Ballistic,
}
