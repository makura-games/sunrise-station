using Robust.Shared.Serialization;

namespace Content.Shared._Sunrise.Shipyard;

/// <summary>
/// Данные внешнего вида консолей верфи.
/// </summary>
[Serializable, NetSerializable]
public enum ShipyardConsoleVisuals : byte
{
    Broken,
}

/// <summary>
/// Слои спрайта консолей верфи.
/// </summary>
public enum ShipyardConsoleVisualLayers : byte
{
    Broken,
}
