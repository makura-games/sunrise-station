using Content.Shared.FixedPoint;
using Content.Shared.Popups;
using Robust.Shared.Map;
using Robust.Shared.Serialization;

namespace Content.Shared._Sunrise.Popups;

[Serializable, NetSerializable]
public sealed class SunriseLegacyDamagePopupEvent(NetCoordinates coordinates, FixedPoint2 amount, PopupType type)
    : EntityEventArgs
{
    public readonly NetCoordinates Coordinates = coordinates;
    public readonly FixedPoint2 Amount = amount;
    public readonly PopupType Type = type;

    public static string Format(FixedPoint2 amount) => amount > 0 ? $"+{amount}" : amount.ToString();
}
