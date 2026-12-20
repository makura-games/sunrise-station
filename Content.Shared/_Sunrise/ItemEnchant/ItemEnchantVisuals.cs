using Robust.Shared.Serialization;

namespace Content.Shared._Sunrise.ItemEnchant;

[Serializable, NetSerializable]
public enum ItemEnchantVisuals : byte
{
    OverlayState,
    OverlayRsi,
}

public enum ItemEnchantLayers : byte
{
    Overlay,
}
