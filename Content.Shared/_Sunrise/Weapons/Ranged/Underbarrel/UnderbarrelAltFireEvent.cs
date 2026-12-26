using Robust.Shared.Map;

namespace Content.Shared._Sunrise.Weapons.Ranged.Underbarrel;

/// <summary>Попытка альтернативного взаимодействия с удерживаемым оружием.</summary>
[ByRefEvent]
public record struct UnderbarrelAltFireEvent(EntityUid User, EntityCoordinates Coordinates, EntityUid? Target, bool Handled = false);
