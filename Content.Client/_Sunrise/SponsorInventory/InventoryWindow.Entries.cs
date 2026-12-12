using Content.Client._Sunrise.Sheetlets;
using Content.Client._Sunrise.Sponsor;
using Content.Client.Stylesheets;
using Content.Sunrise.Interfaces.Shared;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Utility;

namespace Content.Client._Sunrise.SponsorInventory;

public sealed partial class InventoryWindow
{
    private const float EntriesDetailsPreviewSize = 128f;
    private const float EntriesDetailsPreviewScale = 4f;
    // Совпадает с SetWidth карточки InventoryOwnedItemControl и HSeparationOverride сетки.
    private const float OwnedItemCardWidth = 96f;
    private const float EntriesGridSeparation = 4f;

    private static readonly SponsorInventoryItemKind[] EntryKinds =
    [
        SponsorInventoryItemKind.Equipment,
        SponsorInventoryItemKind.Species,
        SponsorInventoryItemKind.Marking,
        SponsorInventoryItemKind.Voice,
        SponsorInventoryItemKind.GhostTheme,
        SponsorInventoryItemKind.Pet,
    ];

    private readonly List<InventoryOwnedItemControl> _ownedItemCards = new();
    private SponsorInventoryItemVisuals _itemVisuals = default!;
    private SponsorInventoryItemKind? _entriesKindFilter;
    private string? _selectedOwnedItemId;

    private void InitializeEntriesTab()
    {
        _itemVisuals = new SponsorInventoryItemVisuals(_prototype, _loc);

        EntriesKindPanel.AddStyleClass(SunriseStyleClass.SponsorInventoryEntryPanel);
        EntriesGridPanel.AddStyleClass(SunriseStyleClass.SponsorInventoryEntryPanel);
        EntriesDetailsPanel.AddStyleClass(SunriseStyleClass.SponsorInventoryEntryPanel);

        EntriesSearch.OnTextChanged += _ => RefreshEntries();

        // Колонки по ширине после раскладки: WrapContainer после смены вкладки переносил ряды по устаревшему замеру.
        EntriesGridHost.OnResized += UpdateEntriesGridColumns;
    }

    private void UpdateEntriesGridColumns()
    {
        var columns = Math.Max(1,
            (int)((EntriesGridHost.Width + EntriesGridSeparation) / (OwnedItemCardWidth + EntriesGridSeparation)));

        if (EntriesGrid.Columns != columns)
            EntriesGrid.Columns = columns;
    }

    private void RefreshInventoryUnavailable()
    {
        InventoryUnavailableLabel.Visible = _sponsorInventory.InventoryUnavailable;
    }

    private void RefreshEntries()
    {
        var owned = SponsorInventoryOwnedItems.Build(_sponsorInventory.Ownership, _itemVisuals.GetName);
        var counts = SponsorInventoryOwnedItems.CountByKind(owned);

        // Вид мог опустеть после обновления данных: тогда показываем все предметы.
        if (_entriesKindFilter is { } kindFilter && !counts.ContainsKey(kindFilter))
            _entriesKindFilter = null;

        RefreshEntriesKinds(owned.Count, counts);

        var visible = SponsorInventoryOwnedItems.Filter(owned, _entriesKindFilter, EntriesSearch.Text);
        if (_selectedOwnedItemId == null || !visible.Exists(o => o.Item.Id == _selectedOwnedItemId))
            _selectedOwnedItemId = visible.Count > 0 ? visible[0].Item.Id : null;

        EntriesGrid.RemoveAllChildren();
        _ownedItemCards.Clear();
        SponsorInventoryOwnedItem? selected = null;

        foreach (var item in visible)
        {
            var isSelected = item.Item.Id == _selectedOwnedItemId;
            if (isSelected)
                selected = item;

            var card = new InventoryOwnedItemControl(item, _itemVisuals.GetVisual(item.Item), isSelected);
            card.OnPressed += _ => SelectOwnedItem(card.Owned);
            _ownedItemCards.Add(card);
            EntriesGrid.AddChild(card);
        }

        EntriesCountLabel.Text = Loc.GetString("sunrise-inventory-entries-count", ("count", visible.Count));
        EntriesEmptyLabel.Visible = visible.Count == 0;
        if (visible.Count == 0)
            EntriesEmptyLabel.Text = Loc.GetString(GetEntriesEmptyTextKey(owned.Count));

        RefreshOwnedItemDetails(selected);
    }

    private string GetEntriesEmptyTextKey(int total)
    {
        if (!_sponsorInventory.HasInventoryData)
        {
            return _sponsorInventory.InventoryUnavailable
                ? "sunrise-inventory-unavailable"
                : "sunrise-inventory-entries-loading";
        }

        return total == 0
            ? "sunrise-inventory-entries-empty"
            : "sunrise-inventory-entries-empty-filtered";
    }

    private void RefreshEntriesKinds(int total, Dictionary<SponsorInventoryItemKind, int> counts)
    {
        EntriesKindList.RemoveAllChildren();
        EntriesKindList.AddChild(CreateEntriesKindButton(null, "sunrise-inventory-entries-kind-all", total));

        foreach (var kind in EntryKinds)
        {
            if (counts.TryGetValue(kind, out var count))
                EntriesKindList.AddChild(CreateEntriesKindButton(kind, GetEntriesKindKey(kind), count));
        }
    }

    private ContainerButton CreateEntriesKindButton(SponsorInventoryItemKind? kind, string locKey, int count)
    {
        var button = new ContainerButton
        {
            HorizontalExpand = true,
            ToggleMode = true,
            Pressed = _entriesKindFilter == kind,
            StyleClasses = { ContainerButton.StyleClassButton },
        };

        var row = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Horizontal,
            Margin = new Thickness(8, 4),
            SeparationOverride = 6,
        };
        row.AddChild(new Label
        {
            Text = Loc.GetString(locKey),
            HorizontalExpand = true,
            ClipText = true,
        });
        row.AddChild(new Label
        {
            Text = count.ToString(),
            StyleClasses = { StyleClass.LabelSubText },
        });
        button.AddChild(row);

        button.OnPressed += _ =>
        {
            _entriesKindFilter = kind;
            RefreshEntries();
        };

        return button;
    }

    private static string GetEntriesKindKey(SponsorInventoryItemKind kind)
    {
        return kind switch
        {
            SponsorInventoryItemKind.Species => "sunrise-inventory-entries-kind-species",
            SponsorInventoryItemKind.Marking => "sunrise-inventory-entries-kind-marking",
            SponsorInventoryItemKind.Voice => "sunrise-inventory-entries-kind-voice",
            SponsorInventoryItemKind.GhostTheme => "sunrise-inventory-entries-kind-ghost-theme",
            SponsorInventoryItemKind.Pet => "sunrise-inventory-entries-kind-pet",
            _ => "sunrise-inventory-entries-kind-equipment",
        };
    }

    // Выбор карточки не пересобирает сетку: меняются только отметка выбора и панель подробностей.
    private void SelectOwnedItem(SponsorInventoryOwnedItem owned)
    {
        _selectedOwnedItemId = owned.Item.Id;

        foreach (var card in _ownedItemCards)
        {
            card.SetSelected(card.Owned.Item.Id == _selectedOwnedItemId);
        }

        RefreshOwnedItemDetails(owned);
    }

    private void RefreshOwnedItemDetails(SponsorInventoryOwnedItem? owned)
    {
        EntriesDetailsPreviewHost.RemoveAllChildren();
        EntriesDetailsOwnership.RemoveAllChildren();
        EntriesDetailsEmptyLabel.Visible = owned == null;
        EntriesDetails.Visible = owned != null;

        if (owned == null)
            return;

        var item = owned.Item;
        var kindName = SponsorInventoryUiText.GetKindName(item.Kind);
        EntriesDetailsPreviewHost.AddChild(new SponsorInventoryItemPreview(
            _itemVisuals.GetVisual(item),
            kindName,
            EntriesDetailsPreviewSize,
            EntriesDetailsPreviewScale));

        EntriesDetailsName.SetMessage(
            FormattedMessage.FromMarkupPermissive($"[bold]{FormattedMessage.EscapeText(owned.Name)}[/bold]"));
        EntriesDetailsKind.Text = kindName;

        EntriesDetailsRarity.Text = SponsorInventoryUiText.GetRarityName(item.Rarity);
        SponsorStoreUiText.ApplyRarity(EntriesDetailsRarity, item.Rarity);
        EntriesDetailsScope.Text = SponsorInventoryUiText.GetScopeText(item.Network);

        foreach (var entry in owned.Entries)
        {
            EntriesDetailsOwnership.AddChild(CreateOwnershipEntryRow(entry));
        }
    }

    private Control CreateOwnershipEntryRow(SponsorInventoryEntry entry)
    {
        var row = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Vertical,
            HorizontalExpand = true,
            SeparationOverride = 1,
        };

        row.AddChild(new Label
        {
            Text = SponsorInventoryUiText.GetOwnershipText(entry),
        });
        row.AddChild(new Label
        {
            Text = Loc.GetString(
                "sunrise-inventory-entry-source",
                ("source", SponsorInventoryUiText.GetSourceName(entry.Source))),
            StyleClasses = { StyleClass.LabelSubText },
        });

        if (entry.Status == SponsorInventoryEntryStatus.Suspended)
        {
            var suspended = new RichTextLabel
            {
                HorizontalExpand = true,
                MaxWidth = 270,
            };
            suspended.SetMessage(
                FormattedMessage.FromUnformatted(
                    SponsorInventoryUiText.GetSuspendedText(entry.PlaytimeLocked, _sponsorInventory.PlaytimeProgress)),
                SponsorInventoryPalette.SuspendedText);
            row.AddChild(suspended);
        }

        return row;
    }
}
