using System.Diagnostics;
using System.Numerics;
using Content.Client._Sunrise.Sheetlets;
using Content.Client._Sunrise.Sheetlets.SciFiStyle;
using Content.Client._Sunrise.SponsorInventory;
using Content.Shared._Sunrise.Helpers;
using Content.Shared._Sunrise.SponsorInventory;
using Content.Shared.Clothing.Components;
using Content.Shared.Roles;
using Content.Sunrise.Interfaces.Shared;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Client._Sunrise.Sponsor;

public sealed partial class SponsorWindow
{
    // Витрина магазина: разделы, отбор, карточки и панель подробностей. Сами позиции собирает SponsorStoreCatalog.
    private const int StoreItemColumns = 5;
    private const int StorePackColumns = 3;

    // Карточки спавнят сущности предпросмотра, поэтому каталог в сотни позиций показывается страницами.
    private const int StoreItemsPerPage = 30;
    private const int StorePacksPerPage = 12;
    private const int StoreDepartmentAny = 0;

    // Длинная подпись выбранного пункта растянула бы кнопку списка, а с ней и боковую панель.
    private const int StoreOptionMaxLength = 20;
    private const float StoreSubsectionIndent = 14f;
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

    private static readonly SponsorStoreEquipmentGroup[] StoreEquipmentGroups =
    [
        SponsorStoreEquipmentGroup.Uniform,
        SponsorStoreEquipmentGroup.Outer,
        SponsorStoreEquipmentGroup.Head,
        SponsorStoreEquipmentGroup.Face,
        SponsorStoreEquipmentGroup.Neck,
        SponsorStoreEquipmentGroup.Back,
        SponsorStoreEquipmentGroup.Belt,
        SponsorStoreEquipmentGroup.Gloves,
        SponsorStoreEquipmentGroup.Shoes,
        SponsorStoreEquipmentGroup.Other,
    ];

    private static readonly SponsorStoreSort[] StoreSorts =
    [
        SponsorStoreSort.Rarity,
        SponsorStoreSort.PriceAscending,
        SponsorStoreSort.PriceDescending,
        SponsorStoreSort.Name,
    ];

    /// <summary>
    /// Раздел витрины в боковой панели: весь каталог, вид предметов, подраздел одежды или наборы.
    /// </summary>
    private readonly record struct StoreSection(
        SponsorStoreCategory Category,
        SponsorInventoryItemKind? Kind = null,
        SponsorStoreEquipmentGroup? Group = null);

    private void RefreshStoreSections()
    {
        // Счётчики зависят только от каталога, поэтому при поиске и смене отбора список не пересобирается.
        var catalog = _sponsorInventory.Catalog;
        if (ReferenceEquals(catalog, _storeSectionsCatalog))
            return;

        _storeSectionsCatalog = catalog;
        StoreSectionList.RemoveAllChildren();
        _storeSectionButtons.Clear();

        var counts = SponsorStoreCatalog.CountSections(catalog, GetStoreEquipmentGroup);

        AddStoreSectionButton(
            new StoreSection(SponsorStoreCategory.Items),
            Loc.GetString("donation-terminal-shop-section-all"),
            counts.Items);

        foreach (var kind in StoreItemKinds)
        {
            if (!counts.Kinds.TryGetValue(kind, out var kindCount))
                continue;

            AddStoreSectionButton(
                new StoreSection(SponsorStoreCategory.Items, kind),
                GetStoreKindSectionName(kind),
                kindCount);

            if (kind != SponsorInventoryItemKind.Equipment || counts.EquipmentGroups.Count < 2)
                continue;

            foreach (var group in StoreEquipmentGroups)
            {
                if (!counts.EquipmentGroups.TryGetValue(group, out var groupCount))
                    continue;

                AddStoreSectionButton(
                    new StoreSection(SponsorStoreCategory.Items, kind, group),
                    GetStoreEquipmentGroupName(group),
                    groupCount);
            }
        }

        if (counts.Packs > 0)
        {
            AddStoreSectionButton(
                new StoreSection(SponsorStoreCategory.Packs),
                Loc.GetString("donation-terminal-shop-category-packs"),
                counts.Packs);
        }

        // Выбранный раздел мог исчезнуть вместе с последней позицией в нём.
        var sectionExists = false;
        foreach (var (section, _) in _storeSectionButtons)
        {
            sectionExists |= section == _storeSection;
        }

        if (!sectionExists)
        {
            _storeSection = new StoreSection(SponsorStoreCategory.Items);
            _storePage = 0;
        }

        UpdateStoreSectionButtons();
    }

    private void AddStoreSectionButton(StoreSection section, string name, int count)
    {
        var button = new Button
        {
            Text = name,
            TextAlign = Label.AlignMode.Left,
            HorizontalExpand = true,
            Margin = new Thickness(section.Group == null ? 0 : StoreSubsectionIndent, 0, 0, 0),
            StyleClasses =
            {
                SunriseStyleClass.StyleClassSciFiPanelButton,
            },
        };

        button.AddChild(new Label
        {
            Text = count.ToString(),
            HorizontalAlignment = HAlignment.Right,
            VerticalAlignment = VAlignment.Center,
        });

        button.OnPressed += _ =>
        {
            if (_storeSection == section)
                return;

            _storeSection = section;
            UpdateStoreSectionButtons();
            RefreshStoreCatalogFromStart();
        };

        _storeSectionButtons.Add((section, button));
        StoreSectionList.AddChild(button);
    }

    private void UpdateStoreSectionButtons()
    {
        foreach (var (section, button) in _storeSectionButtons)
        {
            if (section == _storeSection)
                button.AddStyleClass(SunriseStyleClass.StyleClassSciFiPanelButtonActive);
            else
                button.RemoveStyleClass(SunriseStyleClass.StyleClassSciFiPanelButtonActive);

            // Подразделы раскрыты, только пока выбран их вид: иначе список не помещается без прокрутки.
            if (section.Group != null)
                button.Visible = section.Kind == _storeSection.Kind;
        }
    }

    // У разделов свои названия во множественном числе: подпись вида предмета стоит в единственном.
    private static string GetStoreKindSectionName(SponsorInventoryItemKind kind)
    {
        return Loc.GetString(kind switch
        {
            SponsorInventoryItemKind.Species => "donation-terminal-shop-section-species",
            SponsorInventoryItemKind.Marking => "donation-terminal-shop-section-marking",
            SponsorInventoryItemKind.Voice => "donation-terminal-shop-section-voice",
            SponsorInventoryItemKind.GhostTheme => "donation-terminal-shop-section-ghost-theme",
            SponsorInventoryItemKind.Pet => "donation-terminal-shop-section-pet",
            _ => "donation-terminal-shop-section-equipment",
        });
    }

    private static string GetStoreEquipmentGroupName(SponsorStoreEquipmentGroup group)
    {
        return Loc.GetString(group switch
        {
            SponsorStoreEquipmentGroup.Uniform => "donation-terminal-shop-group-uniform",
            SponsorStoreEquipmentGroup.Outer => "donation-terminal-shop-group-outer",
            SponsorStoreEquipmentGroup.Head => "donation-terminal-shop-group-head",
            SponsorStoreEquipmentGroup.Face => "donation-terminal-shop-group-face",
            SponsorStoreEquipmentGroup.Neck => "donation-terminal-shop-group-neck",
            SponsorStoreEquipmentGroup.Back => "donation-terminal-shop-group-back",
            SponsorStoreEquipmentGroup.Belt => "donation-terminal-shop-group-belt",
            SponsorStoreEquipmentGroup.Gloves => "donation-terminal-shop-group-gloves",
            SponsorStoreEquipmentGroup.Shoes => "donation-terminal-shop-group-shoes",
            _ => "donation-terminal-shop-group-other",
        });
    }

    private SponsorStoreEquipmentGroup GetStoreEquipmentGroup(SponsorInventoryItemInfo item)
    {
        if (_storeEquipmentGroups.TryGetValue(item.Prototype, out var group))
            return group;

        group = _prototype.TryIndex<EntityPrototype>(item.Prototype, out var entity) &&
                entity.TryComp<ClothingComponent>(out var clothing, _entity.ComponentFactory)
            ? SponsorStoreCatalog.GetEquipmentGroup(clothing.Slots)
            : SponsorStoreEquipmentGroup.Other;

        _storeEquipmentGroups[item.Prototype] = group;
        return group;
    }

    private void PopulateStoreFilters()
    {
        StoreFilterList.RemoveAllChildren();
        _storeFilterButtons.Clear();

        AddStoreFilterButton(SponsorStoreFilter.All, "donation-terminal-shop-filter-any");
        AddStoreFilterButton(SponsorStoreFilter.NotOwned, "donation-terminal-shop-filter-not-owned");
        AddStoreFilterButton(SponsorStoreFilter.Purchasable, "donation-terminal-shop-filter-purchasable");
        AddStoreFilterButton(SponsorStoreFilter.Owned, "donation-terminal-shop-filter-owned");
        UpdateStoreFilterButtons();
    }

    private void AddStoreFilterButton(SponsorStoreFilter filter, string locKey)
    {
        var button = new Button
        {
            Text = Loc.GetString(locKey),
            StyleClasses =
            {
                SunriseStyleClass.StyleClassSciFiPanelButton,
            },
        };

        button.OnPressed += _ =>
        {
            _storeFilter = filter;
            UpdateStoreFilterButtons();
            RefreshStoreCatalogFromStart();
        };

        _storeFilterButtons[filter] = button;
        StoreFilterList.AddChild(button);
    }

    private void UpdateStoreFilterButtons()
    {
        foreach (var (filter, button) in _storeFilterButtons)
        {
            if (filter == _storeFilter)
                button.AddStyleClass(SunriseStyleClass.StyleClassSciFiPanelButtonActive);
            else
                button.RemoveStyleClass(SunriseStyleClass.StyleClassSciFiPanelButtonActive);
        }
    }

    private static void ApplyStoreOptionStyle(OptionButton button)
    {
        button.AddStyleClass(SunriseStyleClass.StyleClassSciFiOptionButton);
        button.OptionStyleClasses.Add(SunriseStyleClass.StyleClassSciFiOptionItem);

        // Фон списка лежит во всплывающем окне вне дерева кнопки, поэтому класс вешается прямо на него.
        if (button.OptionsScroll.Parent is not { } popup)
            return;

        foreach (var child in popup.Children)
        {
            if (child is PanelContainer background)
                background.AddStyleClass(SunriseStyleClass.StyleClassSciFiOptionPopup);
        }
    }

    /// <summary>
    /// Выбирает пункт и обрезает его подпись на самой кнопке; в раскрытом списке пункты остаются полными.
    /// </summary>
    private static void SelectStoreOption(OptionButton button, int id)
    {
        button.SelectId(id);

        // Подпись кнопки у OptionButton закрыта, поэтому берётся из дерева её дочерних элементов.
        foreach (var child in button.Children)
        {
            if (child is not BoxContainer box)
                continue;

            foreach (var inner in box.Children)
            {
                if (inner is Label label)
                    label.Text = label.Text?.Trim().TruncateWithEllipsis(StoreOptionMaxLength);
            }
        }
    }

    private void PopulateStoreSort()
    {
        ApplyStoreOptionStyle(StoreSortSelect);

        for (var i = 0; i < StoreSorts.Length; i++)
        {
            StoreSortSelect.AddItem(
                Loc.GetString(StoreSorts[i] switch
                {
                    SponsorStoreSort.PriceAscending => "donation-terminal-shop-sort-price-ascending",
                    SponsorStoreSort.PriceDescending => "donation-terminal-shop-sort-price-descending",
                    SponsorStoreSort.Name => "donation-terminal-shop-sort-name",
                    _ => "donation-terminal-shop-sort-rarity",
                }),
                i);
        }

        SelectStoreOption(StoreSortSelect, Array.IndexOf(StoreSorts, _storeSort));
        StoreSortSelect.OnItemSelected += args =>
        {
            SelectStoreOption(StoreSortSelect, args.Id);
            _storeSort = StoreSorts[args.Id];
            RefreshStoreCatalogFromStart();
        };
    }

    private void PopulateStoreDepartments()
    {
        ApplyStoreOptionStyle(StoreDepartmentFilter);

        foreach (var department in _prototype.EnumeratePrototypes<DepartmentPrototype>())
        {
            if (!department.EditorHidden)
                _storeDepartments.Add(department);
        }

        _storeDepartments.Sort(DepartmentUIComparer.Instance);

        StoreDepartmentFilter.AddItem(Loc.GetString("donation-terminal-shop-department-any"), StoreDepartmentAny);
        for (var i = 0; i < _storeDepartments.Count; i++)
        {
            StoreDepartmentFilter.AddItem(Loc.GetString(_storeDepartments[i].Name), i + 1);
        }

        SelectStoreOption(StoreDepartmentFilter, StoreDepartmentAny);
        StoreDepartmentFilter.OnItemSelected += args =>
        {
            SelectStoreOption(StoreDepartmentFilter, args.Id);
            _storeDepartment = args.Id == StoreDepartmentAny
                ? null
                : _storeDepartments[args.Id - 1];
            RefreshStoreCatalogFromStart();
        };
    }

    private Func<SponsorInventoryItemInfo, bool>? GetStoreItemFilter()
    {
        if (_storeSection.Group == null && _storeDepartment == null)
            return null;

        return MatchesStoreItem;
    }

    private bool MatchesStoreItem(SponsorInventoryItemInfo item)
    {
        if (_storeSection.Group is { } group &&
            (item.Kind != SponsorInventoryItemKind.Equipment || GetStoreEquipmentGroup(item) != group))
        {
            return false;
        }

        if (_storeDepartment == null)
            return true;

        // Отбор по отделу ищет вещи именно для него: предметы без списка профессий и отделов доступны всем и скрываются.
        if (item.Usage.Jobs.Length == 0 && item.Usage.Departments.Length == 0)
            return false;

        foreach (var job in _storeDepartment.Roles)
        {
            if (SunriseInventoryValidation.IsUsageAllowed(item, job.Id, _prototype))
                return true;
        }

        return false;
    }

    /// <summary>
    /// Пересобирает витрину с первой страницы: условия отбора изменились, прежняя страница потеряла смысл.
    /// </summary>
    private void RefreshStoreCatalogFromStart()
    {
        _storePage = 0;
        StoreCatalogScroll.SetScrollValue(Vector2.Zero);
        RefreshStoreCatalog();
    }

    private void ChangeStorePage(int delta)
    {
        _storePage += delta;
        StoreCatalogScroll.SetScrollValue(Vector2.Zero);
        RefreshStoreCatalog();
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
        RefreshStoreSections();

        StoreCatalogGrid.RemoveAllChildren();
        _storeCards.Clear();
        _storeCardBuildQueue.Clear();
        var previous = _selectedStoreEntry;
        var packs = _storeSection.Category == SponsorStoreCategory.Packs;

        _storeEntries.Clear();
        _storeEntries.AddRange(SponsorStoreCatalog.Build(
            _sponsorInventory.Catalog,
            _sponsorInventory.Ownership,
            _storeText,
            new SponsorStoreQuery(
                _storeSection.Category,
                _storeFilter,
                StoreSearch.Text,
                _storeSection.Kind,
                _sponsorInventory.GetBalance(),
                _storeSort,
                GetStoreItemFilter())));

        var pageSize = packs ? StorePacksPerPage : StoreItemsPerPage;
        var pageCount = Math.Max(1, (_storeEntries.Count + pageSize - 1) / pageSize);
        _storePage = Math.Clamp(_storePage, 0, pageCount - 1);
        var pageStart = _storePage * pageSize;
        var pageEnd = Math.Min(pageStart + pageSize, _storeEntries.Count);

        _selectedStoreEntry = GetVisibleStoreEntry(previous, pageStart, pageEnd);

        StoreCatalogGrid.Columns = packs ? StorePackColumns : StoreItemColumns;
        for (var i = pageStart; i < pageEnd; i++)
        {
            _storeCardBuildQueue.Enqueue(_storeEntries[i]);
        }

        ProcessStoreCatalogBuild();

        StoreDepartmentBlock.Visible = !packs;
        StoreEmptyLabel.Visible = _storeEntries.Count == 0;
        StoreEmptyLabel.Text = Loc.GetString(GetStoreEmptyTextKey());
        StoreCatalogCountLabel.Text = Loc.GetString("donation-terminal-inventory-count", ("count", _storeEntries.Count));
        StorePager.Visible = pageCount > 1;
        StorePageLabel.Text = Loc.GetString(
            "donation-terminal-shop-page",
            ("page", _storePage + 1),
            ("total", pageCount));
        StorePagePrevButton.Disabled = _storePage == 0;
        StorePageNextButton.Disabled = _storePage >= pageCount - 1;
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

        return _storeSection.Category == SponsorStoreCategory.Packs
            ? "donation-terminal-shop-empty-packs"
            : "donation-terminal-shop-empty";
    }

    private Control CreateStoreCard(SponsorStoreEntry entry)
    {
        var selected = IsSameStoreEntry(_selectedStoreEntry, entry);

        if (entry.Kind == SponsorStoreEntryKind.Pack)
        {
            var buyText = Loc.GetString(entry.Owned
                ? "donation-terminal-owned-short"
                : "donation-terminal-buy");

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

            var packCard = new SponsorStorePackCard(
                entry,
                visuals,
                placeholders,
                buyText,
                !CanBuyStoreEntry(entry),
                selected);
            packCard.OnSelected += () => SelectStoreEntry(entry);
            packCard.OnBuyPressed += () => ShowPurchaseConfirmation(entry);
            return packCard;
        }

        var item = entry.Items[0];
        var card = new SponsorStoreItemCard(
            entry,
            _itemVisuals.GetVisual(item),
            SponsorInventoryUiText.GetKindName(item.Kind),
            selected);
        card.OnSelected += () => SelectStoreEntry(entry);
        return card;
    }

    private static bool IsSameStoreEntry(SponsorStoreEntry? left, SponsorStoreEntry? right)
    {
        return left != null &&
               right != null &&
               left.Kind == right.Kind &&
               left.Id == right.Id;
    }

    /// <summary>
    /// Выбранная позиция остаётся выбранной, только пока она на текущей странице; иначе берётся первая на странице.
    /// </summary>
    private SponsorStoreEntry? GetVisibleStoreEntry(SponsorStoreEntry? previous, int pageStart, int pageEnd)
    {
        if (pageStart >= pageEnd)
            return null;

        for (var i = pageStart; i < pageEnd; i++)
        {
            if (IsSameStoreEntry(_storeEntries[i], previous))
                return _storeEntries[i];
        }

        return _storeEntries[pageStart];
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
        var packs = _storeSection.Category == SponsorStoreCategory.Packs;
        StoreDetailsTitleLabel.Text = Loc.GetString(packs
            ? "donation-terminal-shop-details-pack-title"
            : "donation-terminal-shop-details-title");
        StoreDetailsEmptyLabel.SetMessage(
            FormattedMessage.FromUnformatted(Loc.GetString(packs
                ? "donation-terminal-shop-details-pack-placeholder"
                : "donation-terminal-shop-details-placeholder")),
            SciFiPalette.TextMuted);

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

        var equipment = entry.Kind == SponsorStoreEntryKind.Item &&
                        entry.Items[0].Kind == SponsorInventoryItemKind.Equipment;
        StoreDetailsUsageBlock.Visible = equipment;
        if (equipment)
        {
            StoreDetailsUsageValue.SetMessage(
                FormattedMessage.FromUnformatted(GetStoreUsageText(entry.Items[0])),
                SciFiPalette.Text);
        }

        var description = BuildStoreDetailsText(entry);
        StoreDetailsDescriptionBlock.Visible = description.Length > 0;
        StoreDetailsDescriptionLabel.SetMessage(
            FormattedMessage.FromUnformatted(description),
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
        }

        return string.Join("\n", lines);
    }

    /// <summary>
    /// Кому каталог разрешает носить предмет: строки с профессиями, отделами и исключениями либо «все профессии».
    /// </summary>
    private string GetStoreUsageText(SponsorInventoryItemInfo item)
    {
        var lines = new List<string>();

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

        return lines.Count == 0
            ? Loc.GetString("donation-terminal-shop-details-usage-any")
            : string.Join("\n", lines);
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
