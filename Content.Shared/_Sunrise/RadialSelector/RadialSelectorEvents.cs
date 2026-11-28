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

    /// <summary>
    /// Персональные варианты меню по сетевой сущности пользователя.
    /// Движок отправляет весь словарь всем пользователям открытого интерфейса.
    /// </summary>
    public readonly Dictionary<NetEntity, List<RadialSelectorEntry>> PersonalEntries;

    public RadialSelectorBuiState(
        List<RadialSelectorEntry> entries,
        Dictionary<NetEntity, List<RadialSelectorEntry>>? personalEntries = null)
    {
        Entries = entries;
        PersonalEntries = personalEntries ?? new Dictionary<NetEntity, List<RadialSelectorEntry>>();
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
