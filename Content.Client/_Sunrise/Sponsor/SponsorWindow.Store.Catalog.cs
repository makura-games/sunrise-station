using System.Diagnostics;
using System.Numerics;
using Content.Client._Sunrise.Sheetlets;
using Content.Client._Sunrise.Sheetlets.SciFiStyle;
using Content.Client._Sunrise.SponsorInventory;
using Content.Shared.Roles;
using Content.Sunrise.Interfaces.Shared;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Utility;

namespace Content.Client._Sunrise.Sponsor;

public sealed partial class SponsorWindow
{
    // Витрина магазина: отбор, карточки и панель подробностей. Сами позиции собирает SponsorStoreCatalog.
    private const int StoreKindFilterAll = 0;
    private const float StorePackContentPreviewSize = 50f;
    private const float StorePreviewPixelsPerUnit = 32f;
    private static readonly TimeSpan StoreCatalogBuildFrameBudget = TimeSpan.FromMilliseconds(3);

    private static readonly SponsorInventoryItemKind[] StoreItemKinds =
    [
        SponsorInventoryItemKind.Equipment,
        SponsorInventoryItemKind.Species,
        SponsorInventoryItemKind.Marking,
        SponsorInventoryItemKind.Voice,
        SponsorInventoryItemKind.GhostTheme,
        SponsorInventoryItemKind.Pet,
    ];

    private void PopulateStoreCategories()
    {
        StoreCategoryList.RemoveAllChildren();
        _storeCategoryButtons.Clear();

        AddStoreCategoryButton(SponsorStoreCategory.Items, "donation-terminal-shop-category-items");
        AddStoreCategoryButton(SponsorStoreCategory.Packs, "donation-terminal-shop-category-packs");
        UpdateStoreCategoryButtons();
    }

    private void AddStoreCategoryButton(SponsorStoreCategory category, string locKey)
    {
        var button = new Button
        {
            Text = Loc.GetString(locKey),
            HorizontalExpand = true,
            StyleClasses =
            {
                SunriseStyleClass.StyleClassSciFiPanelButton,
            },
        };

        button.OnPressed += _ =>
        {
            _storeCategory = category;
            _selectedStoreEntry = null;
            UpdateStoreCategoryButtons();
            UpdateStoreFilterButtons();
            RefreshStoreCatalog();
        };

        _storeCategoryButtons[category] = button;
        StoreCategoryList.AddChild(button);
    }

    private void UpdateStoreCategoryButtons()
    {
        foreach (var (category, button) in _storeCategoryButtons)
        {
            if (category == _storeCategory)
                button.AddStyleClass(SunriseStyleClass.StyleClassSciFiPanelButtonActive);
            else
                button.RemoveStyleClass(SunriseStyleClass.StyleClassSciFiPanelButtonActive);
        }

        // Вид есть только у предметов: наборы по нему не отбираются.
        StoreKindFilter.Visible = _storeCategory == SponsorStoreCategory.Items;
    }

    private void PopulateStoreFilters()
    {
        StoreFilterList.RemoveAllChildren();
        _storeFilterButtons.Clear();

        AddStoreFilterButton(SponsorStoreFilter.All, "donation-terminal-shop-filter-all");
        AddStoreFilterButton(SponsorStoreFilter.Purchasable, "donation-terminal-shop-filter-purchasable");
        AddStoreFilterButton(SponsorStoreFilter.Owned, "donation-terminal-shop-filter-owned");
        UpdateStoreFilterButtons();
    }

    private void AddStoreFilterButton(SponsorStoreFilter filter, string locKey)
    {
        var button = new Button
        {
            Text = Loc.GetString(locKey),
            HorizontalExpand = true,
            StyleClasses =
            {
                SunriseStyleClass.StyleClassSciFiPanelButton,
            },
        };

        button.OnPressed += _ =>
        {
            _storeFilter = filter;
            UpdateStoreFilterButtons();
            RefreshStoreCatalog();
        };

        _storeFilterButtons[filter] = button;
        StoreFilterList.AddChild(button);
    }

    private void UpdateStoreFilterButtons()
    {
        if (_storeFilterButtons.TryGetValue(SponsorStoreFilter.All, out var allButton))
        {
            allButton.Text = Loc.GetString(_storeCategory == SponsorStoreCategory.Packs
                ? "donation-terminal-shop-filter-all-packs"
                : "donation-terminal-shop-filter-all");
        }

        foreach (var (filter, button) in _storeFilterButtons)
        {
            if (filter == _storeFilter)
                button.AddStyleClass(SunriseStyleClass.StyleClassSciFiPanelButtonActive);
            else
                button.RemoveStyleClass(SunriseStyleClass.StyleClassSciFiPanelButtonActive);
        }
    }

    private void PopulateStoreKindFilter()
    {
        StoreKindFilter.AddItem(Loc.GetString("donation-terminal-shop-kind-all"), StoreKindFilterAll);
        for (var i = 0; i < StoreItemKinds.Length; i++)
        {
            StoreKindFilter.AddItem(SponsorInventoryUiText.GetKindName(StoreItemKinds[i]), i + 1);
        }

        StoreKindFilter.SelectId(StoreKindFilterAll);
        StoreKindFilter.OnItemSelected += args =>
        {
            StoreKindFilter.SelectId(args.Id);
            _storeItemKind = args.Id == StoreKindFilterAll
                ? null
                : StoreItemKinds[args.Id - 1];
            RefreshStoreCatalog();
        };
    }

    private void RefreshStoreCatalog()
    {
        // Карточки спавнят сущности предпросмотра, поэтому вне вкладки магазина сборка откладывается до её показа.
        if (!ShopContent.Visible)
        {
            _storeCatalogDirty = true;
            return;
        }

        _storeCatalogDirty = false;
        StoreCatalogGrid.RemoveAllChildren();
        _storeCards.Clear();
        _storeCardBuildQueue.Clear();
        var previous = _selectedStoreEntry;

        _storeEntries.Clear();
        _storeEntries.AddRange(SponsorStoreCatalog.Build(
            _sponsorInventory.Catalog,
            _sponsorInventory.Ownership,
            _storeText,
            new SponsorStoreQuery(
                _storeCategory,
                _storeFilter,
                StoreSearch.Text,
                _storeItemKind,
                _sponsorInventory.GetBalance())));

        _selectedStoreEntry = GetVisibleStoreEntry(previous);

        foreach (var entry in _storeEntries)
        {
            _storeCardBuildQueue.Enqueue(entry);
        }

        ProcessStoreCatalogBuild();

        StoreEmptyLabel.Visible = _storeEntries.Count == 0;
        StoreEmptyLabel.Text = Loc.GetString(GetStoreEmptyTextKey());
        StoreCatalogTitleLabel.Text = Loc.GetString(_storeCategory == SponsorStoreCategory.Packs
            ? "donation-terminal-shop-catalog-packs"
            : "donation-terminal-shop-catalog");
        StoreCatalogCountLabel.Text = Loc.GetString("donation-terminal-inventory-count", ("count", _storeEntries.Count));
        RefreshStoreDetails();
    }

    private void ProcessStoreCatalogBuild()
    {
        if (!ShopContent.Visible || _storeCardBuildQueue.Count == 0)
            return;

        // Цена карточки сильно зависит от предпросмотра, поэтому ограничиваем время кадра, а не число карточек.
        var start = Stopwatch.GetTimestamp();
        while (_storeCardBuildQueue.TryDequeue(out var entry))
        {
            var card = CreateStoreCard(entry);
            _storeCards.Add((entry, card));
            StoreCatalogGrid.AddChild(card);

            if (Stopwatch.GetElapsedTime(start) >= StoreCatalogBuildFrameBudget)
                break;
        }
    }

    private string GetStoreEmptyTextKey()
    {
        if (_sponsorInventory.InventoryUnavailable)
            return "donation-terminal-shop-unavailable";

        if (_sponsorInventory.HasInventoryData)
            return "donation-terminal-shop-empty-filtered";

        return _storeCategory == SponsorStoreCategory.Packs
            ? "donation-terminal-shop-empty-packs"
            : "donation-terminal-shop-empty";
    }

    private Control CreateStoreCard(SponsorStoreEntry entry)
    {
        var selected = IsSameStoreEntry(_selectedStoreEntry, entry);
        var buyText = Loc.GetString(entry.Owned
            ? "donation-terminal-owned-short"
            : "donation-terminal-buy");
        var buyDisabled = !CanBuyStoreEntry(entry);

        if (entry.Kind == SponsorStoreEntryKind.Pack)
        {
            // У набора с обложкой показывается она, иначе предметы сменяют друг друга.
            var previewItems = entry.PreviewItem != null
                ? new SponsorInventoryItemInfo[] { entry.PreviewItem }
                : entry.Items;
            var visuals = new SponsorInventoryItemVisual[previewItems.Length];
            var placeholders = new string[previewItems.Length];
            for (var i = 0; i < previewItems.Length; i++)
            {
                visuals[i] = _itemVisuals.GetVisual(previewItems[i]);
                placeholders[i] = SponsorInventoryUiText.GetKindName(previewItems[i].Kind);
            }

            var packCard = new SponsorStorePackCard(entry, visuals, placeholders, buyText, buyDisabled, selected);
            packCard.OnSelected += () => SelectStoreEntry(entry);
            packCard.OnBuyPressed += () => ShowPurchaseConfirmation(entry);
            return packCard;
        }

        var item = entry.Items[0];
        var card = new SponsorStoreItemCard(
            entry,
            _itemVisuals.GetVisual(item),
            SponsorInventoryUiText.GetKindName(item.Kind),
            buyText,
            buyDisabled,
            selected,
            _sponsorInventory.PlaytimeProgress);
        card.OnSelected += () => SelectStoreEntry(entry);
        card.OnBuyPressed += () => ShowPurchaseConfirmation(entry);
        return card;
    }

    private static bool IsSameStoreEntry(SponsorStoreEntry? left, SponsorStoreEntry? right)
    {
        return left != null &&
               right != null &&
               left.Kind == right.Kind &&
               left.Id == right.Id;
    }

    private SponsorStoreEntry? GetVisibleStoreEntry(SponsorStoreEntry? previous)
    {
        if (_storeEntries.Count == 0)
            return null;

        foreach (var entry in _storeEntries)
        {
            if (IsSameStoreEntry(entry, previous))
                return entry;
        }

        return _storeEntries[0];
    }

    private void SelectStoreEntry(SponsorStoreEntry entry)
    {
        if (IsSameStoreEntry(_selectedStoreEntry, entry))
            return;

        _selectedStoreEntry = entry;

        // Сетку не пересобираем: в ней куклы и сущности предпросмотра, их пересоздание заметно подтормаживает.
        foreach (var (cardEntry, card) in _storeCards)
        {
            var selected = IsSameStoreEntry(cardEntry, entry);
            switch (card)
            {
                case SponsorStoreItemCard itemCard:
                    itemCard.SetSelected(selected);
                    break;
                case SponsorStorePackCard packCard:
                    packCard.SetSelected(selected);
                    break;
            }
        }

        RefreshStoreDetails();
    }

    /// <summary>
    /// Пересобирает позицию по текущим каталогу и владению; null — позиции больше нет в продаже.
    /// </summary>
    private SponsorStoreEntry? RebuildStoreEntry(SponsorStoreEntry entry)
    {
        var catalog = _sponsorInventory.Catalog;
        var ownership = _sponsorInventory.Ownership;

        if (entry.Kind == SponsorStoreEntryKind.Pack)
        {
            return catalog.TryGetPack(entry.Id, out var pack)
                ? SponsorStoreCatalog.CreatePackEntry(pack, catalog, ownership, _storeText)
                : null;
        }

        return catalog.TryGetItem(entry.Id, out var item)
            ? SponsorStoreCatalog.CreateItemEntry(item, ownership, _storeText)
            : null;
    }

    private void RefreshStoreDetails()
    {
        StoreDetailsPreviewHost.RemoveAllChildren();
        StoreDetailsTitleLabel.Text = Loc.GetString(_storeCategory == SponsorStoreCategory.Packs
            ? "donation-terminal-shop-details-pack-title"
            : "donation-terminal-shop-details-title");
        StoreDetailsEmptyLabel.Text = Loc.GetString(_storeCategory == SponsorStoreCategory.Packs
            ? "donation-terminal-shop-details-pack-placeholder"
            : "donation-terminal-shop-details-placeholder");

        var entry = _selectedStoreEntry;
        if (entry == null)
        {
            StoreDetailsContent.Visible = false;
            StoreDetailsEmptyLabel.Visible = true;
            StoreDetailsBuyButton.Disabled = true;
            return;
        }

        StoreDetailsEmptyLabel.Visible = false;
        StoreDetailsContent.Visible = true;
        StoreDetailsNameLabel.SetMessage(FormattedMessage.FromUnformatted(entry.Name), SciFiPalette.Text);
        StoreDetailsNameLabel.ToolTip = entry.Name;
        SetCurrencyPriceRow(StoreDetailsPriceLabel, StoreDetailsPriceIcon, StoreDetailsPriceValueLabel, entry.Price);
        StoreDetailsKindBadge.Visible = entry.Kind == SponsorStoreEntryKind.Item;
        if (entry.Kind == SponsorStoreEntryKind.Item)
            StoreDetailsKindLabel.Text = SponsorInventoryUiText.GetKindName(entry.Items[0].Kind);

        StoreDetailsRarityLabel.Text = SponsorInventoryUiText.GetRarityName(entry.Rarity);
        SponsorStoreUiText.ApplyRarity(StoreDetailsRarityLabel, entry.Rarity);
        SponsorStoreUiText.ApplyState(StoreDetailsStateLabel, entry, _sponsorInventory.PlaytimeProgress);
        StoreDetailsScopeValue.Text = SponsorInventoryUiText.GetScopeText(entry.Network);
        StoreDetailsTierValue.SetMessage(
            FormattedMessage.FromUnformatted(GetStoreRequiredLevelText(entry)),
            SciFiPalette.Text);
        StoreDetailsDescriptionLabel.SetMessage(
            FormattedMessage.FromUnformatted(BuildStoreDetailsText(entry)),
            SciFiPalette.TextMuted);
        StoreDetailsBuyButton.Text = Loc.GetString(entry.Owned
            ? "donation-terminal-owned"
            : "donation-terminal-buy");
        StoreDetailsBuyButton.Disabled = !CanBuyStoreEntry(entry);

        AddStoreEntryPreview(StoreDetailsPreviewHost, entry, StoreDetailsPreviewSize);
    }

    private string BuildStoreDetailsText(SponsorStoreEntry entry)
    {
        var lines = new List<string>();

        if (!string.IsNullOrWhiteSpace(entry.Description))
            lines.Add(entry.Description);

        if (entry.Kind == SponsorStoreEntryKind.Pack)
        {
            lines.Add(GetPackOwnedText(entry));
            lines.Add(Loc.GetString(
                "donation-terminal-inventory-pack-items",
                ("items", string.Join(", ", entry.ItemNames))));

            if (entry.PartiallyOwned)
                lines.Add(Loc.GetString("donation-terminal-inventory-pack-price-not-reduced"));

            return string.Join("\n", lines);
        }

        var item = entry.Items[0];
        var jobs = GetJobListText(item.Usage.Jobs);
        if (!string.IsNullOrWhiteSpace(jobs))
            lines.Add(Loc.GetString("donation-terminal-inventory-jobs", ("jobs", jobs)));

        var departments = GetDepartmentListText(item.Usage.Departments);
        if (!string.IsNullOrWhiteSpace(departments))
        {
            lines.Add(Loc.GetString(
                "donation-terminal-inventory-departments",
                ("departments", departments)));
        }

        var excludedJobs = GetJobListText(item.Usage.ExcludeJobs);
        if (!string.IsNullOrWhiteSpace(excludedJobs))
        {
            lines.Add(Loc.GetString(
                "donation-terminal-inventory-excluded-jobs",
                ("jobs", excludedJobs)));
        }

        return string.Join("\n", lines);
    }

    private static string GetPackOwnedText(SponsorStoreEntry entry)
    {
        return Loc.GetString(
            "donation-terminal-inventory-pack-owned",
            ("owned", entry.OwnedItemCount),
            ("total", entry.TotalItemCount));
    }

    private void AddStoreEntryPreview(Control host, SponsorStoreEntry entry, int previewSize)
    {
        if (entry.Kind == SponsorStoreEntryKind.Pack && entry.Items.Length > 1)
        {
            var grid = new GridContainer
            {
                Columns = 2,
                HSeparationOverride = 4,
                VSeparationOverride = 4,
                HorizontalAlignment = HAlignment.Center,
                VerticalAlignment = VAlignment.Center,
            };

            foreach (var packItem in entry.Items)
            {
                grid.AddChild(CreateStoreItemPreview(packItem, StorePackContentPreviewSize));
            }

            host.AddChild(new ScrollContainer
            {
                SetSize = new Vector2(previewSize, previewSize),
                HScrollEnabled = false,
                VScrollEnabled = true,
                Children =
                {
                    grid,
                },
            });
            return;
        }

        host.AddChild(CreateStoreItemPreview(entry.PreviewItem ?? entry.Items[0], previewSize));
    }

    private SponsorInventoryItemPreview CreateStoreItemPreview(SponsorInventoryItemInfo item, float size)
    {
        return new SponsorInventoryItemPreview(
            _itemVisuals.GetVisual(item),
            SponsorInventoryUiText.GetKindName(item.Kind),
            size,
            size / StorePreviewPixelsPerUnit);
    }

    private string GetStoreRequiredLevelText(SponsorStoreEntry entry)
    {
        if (entry.IncludedInTiers.Length == 0)
            return Loc.GetString("donation-terminal-shop-details-no-level");

        var tierNames = new List<string>();
        foreach (var tier in entry.IncludedInTiers)
        {
            var tierInfo = GetSponsorTier(tier);
            tierNames.Add(tierInfo == null
                ? Loc.GetString("donation-terminal-sponsor-tier", ("tier", tier))
                : GetSponsorTierName(tierInfo));
        }

        return string.Join(", ", tierNames);
    }

    private bool CanBuyStoreEntry(SponsorStoreEntry entry)
    {
        return SponsorStoreCatalog.CanBuy(entry, _sponsorInventory.GetBalance());
    }

    private string GetJobListText(string[]? jobIds)
    {
        if (jobIds is not { Length: > 0 })
            return string.Empty;

        var jobNames = new List<string>();
        foreach (var jobId in jobIds)
        {
            if (string.IsNullOrWhiteSpace(jobId))
                continue;

            if (_prototype.TryIndex<JobPrototype>(jobId, out var jobPrototype))
                jobNames.Add(jobPrototype.LocalizedName);
            else
                jobNames.Add(jobId);
        }

        jobNames.Sort((a, b) => string.Compare(a, b, StringComparison.OrdinalIgnoreCase));
        return string.Join(", ", jobNames);
    }

    private string GetDepartmentListText(string[]? departmentIds)
    {
        if (departmentIds is not { Length: > 0 })
            return string.Empty;

        var departmentNames = new List<string>();
        foreach (var departmentId in departmentIds)
        {
            if (string.IsNullOrWhiteSpace(departmentId))
                continue;

            if (_prototype.TryIndex<DepartmentPrototype>(departmentId, out var departmentPrototype))
                departmentNames.Add(Loc.GetString(departmentPrototype.Name));
            else
                departmentNames.Add(departmentId);
        }

        departmentNames.Sort((a, b) => string.Compare(a, b, StringComparison.OrdinalIgnoreCase));
        return string.Join(", ", departmentNames);
    }

    /// <summary>
    /// Названия и описания позиций витрины: текст сайта, иначе текст прототипа или запасная строка.
    /// </summary>
    private sealed class StoreTextSource(SponsorInventoryItemVisuals visuals) : ISponsorStoreTextSource
    {
        private readonly SponsorInventoryItemVisuals _visuals = visuals;

        public string GetItemName(SponsorInventoryItemInfo item)
        {
            return _visuals.GetName(item);
        }

        public string GetItemDescription(SponsorInventoryItemInfo item)
        {
            return _visuals.GetDescription(item);
        }

        public string GetPackName(SponsorInventoryPackInfo pack)
        {
            return string.IsNullOrWhiteSpace(pack.Name)
                ? Loc.GetString("donation-terminal-inventory-pack-name", ("pack", FormatPackId(pack.Id)))
                : SponsorInventoryUiText.CapitalizeName(pack.Name);
        }

        public string GetPackDescription(SponsorInventoryPackInfo pack, int itemCount)
        {
            return string.IsNullOrWhiteSpace(pack.Description)
                ? Loc.GetString("donation-terminal-inventory-pack-description", ("count", itemCount))
                : pack.Description;
        }

        private static string FormatPackId(string packId)
        {
            if (string.IsNullOrWhiteSpace(packId))
                return packId;

            var words = packId.Replace('_', '-').Split('-', StringSplitOptions.RemoveEmptyEntries);
            for (var i = 0; i < words.Length; i++)
            {
                var word = words[i];
                if (word.Length == 0)
                    continue;

                words[i] = string.Concat(char.ToUpperInvariant(word[0]).ToString(), word.Substring(1));
            }

            return string.Join(" ", words);
        }
    }
}
