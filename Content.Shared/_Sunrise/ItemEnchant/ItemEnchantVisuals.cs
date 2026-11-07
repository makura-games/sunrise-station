using Robust.Shared.Serialization;

namespace Content.Shared._Sunrise.ItemEnchant;

[Serializable, NetSerializable]
public enum ItemEnchantVisuals : byte
{
    OverlayState,
    InhandPrefix,
}

public enum ItemEnchantLayers : byte
{
    Overlay,
}
