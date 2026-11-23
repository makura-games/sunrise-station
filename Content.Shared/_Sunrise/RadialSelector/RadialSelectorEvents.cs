using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;
using Robust.Shared.Utility;

namespace Content.Shared._Sunrise.RadialSelector;

/// <summary>
/// Universal entry model for radial selection menus.
/// </summary>
[Serializable, NetSerializable]
public sealed record RadialSelectorEntry(
    string Id,
    string Text,
    string? PrototypeId = null,
    string? TexturePath = null,
    SpriteSpecifier? Icon = null,
    Color? Modulate = null,
    bool KeepOpenOnSelect = false);

/// <summary>
/// Universal BoundUserInterfaceState for radial selectors.
/// </summary>
[Serializable, NetSerializable]
public sealed class RadialSelectorBuiState : BoundUserInterfaceState
{
    public readonly List<RadialSelectorEntry> Entries;

    public RadialSelectorBuiState(List<RadialSelectorEntry> entries)
    {
        Entries = entries;
    }
}

/// <summary>
/// Universal client-to-server message carrying the selected entry id in a radial menu.
/// </summary>
[Serializable, NetSerializable]
public sealed class RadialSelectorSelectedMessage : BoundUserInterfaceMessage
{
    public readonly string SelectedId;

    public RadialSelectorSelectedMessage(string selectedId)
    {
        SelectedId = selectedId;
    }
}
