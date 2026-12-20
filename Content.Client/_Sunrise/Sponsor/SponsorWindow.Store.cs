using Content.Client._Sunrise.Sheetlets.SciFiStyle;
using Content.Client._Sunrise.SponsorInventory;
using Content.Shared._Sunrise.Helpers;
using Content.Shared._Sunrise.SponsorInventory;
using Content.Shared.Roles;
using Content.Sunrise.Interfaces.Shared;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Prototypes;

namespace Content.Client._Sunrise.Sponsor;

public sealed partial class SponsorWindow
{
    [Dependency] private IEntityManager _entity = default!;
    [Dependency] private IPrototypeManager _prototype = default!;

    private readonly List<SponsorStoreEntry> _storeEntries = new();
    private readonly List<(SponsorStoreEntry Entry, Control Card)> _storeCards = new();
    private readonly Queue<SponsorStoreEntry> _storeCardBuildQueue = new();
    private bool _storeCatalogDirty = true;
    private readonly List<(StoreSection Section, Button Button)> _storeSectionButtons = new();
    private readonly Dictionary<SponsorStoreFilter, Button> _storeFilterButtons = new();
    private readonly Dictionary<string, SponsorStoreEquipmentGroup> _storeEquipmentGroups = new();
    private readonly List<DepartmentPrototype> _storeDepartments = new();

    // Система пересоздаётся при каждом подключении, поэтому обновляем ссылку перед прогревом и открытием.
    private SunriseInventorySystem _sponsorInventory = default!;
    private SponsorInventoryItemVisuals _itemVisuals = default!;
    private ISponsorStoreTextSource _storeText = default!;
    private StoreSection _storeSection = new(SponsorStoreCategory.Items);
    private SponsorStoreFilter _storeFilter = SponsorStoreFilter.All;
    private SponsorStoreSort _storeSort = SponsorStoreSort.Rarity;
    private DepartmentPrototype? _storeDepartment;
    private int _storePage;
    private SponsorInventoryCatalog? _storeSectionsCatalog;
    private SponsorStoreEntry? _selectedStoreEntry;
    private SponsorStoreEntry? _pendingPurchaseEntry;
    private DonationTerminalTab _purchaseReturnTab = DonationTerminalTab.Shop;

    private void InitializeSponsorShopUi()
    {
        _sponsorInventory = _entity.System<SunriseInventorySystem>();
        _itemVisuals = new SponsorInventoryItemVisuals(_prototype, IoCManager.Resolve<ILocalizationManager>());
        _storeText = new StoreTextSource(_itemVisuals);

        StoreSearch.OnTextChanged += _ => RefreshStoreCatalogFromStart();
        StorePagePrevButton.OnPressed += _ => ChangeStorePage(-1);
        StorePageNextButton.OnPressed += _ => ChangeStorePage(1);
        StoreDetailsBuyButton.OnPressed += _ =>
        {
            if (_selectedStoreEntry != null)
                ShowPurchaseConfirmation(_selectedStoreEntry);
        };
        PurchaseCancelButton.OnPressed += _ => HidePurchaseConfirmation();
        PurchaseConfirmButton.OnPressed += _ => ConfirmPendingPurchase();
        PurchaseResultBackButton.OnPressed += _ => SelectTab(_purchaseReturnTab);
        PurchaseResultBackButton.TextAlign = Label.AlignMode.Center;
        StoreDetailsBuyButton.TextAlign = Label.AlignMode.Center;

        PopulateStoreFilters();
        PopulateStoreSort();
        PopulateStoreDepartments();
    }

    private void BindSponsorInventory()
    {
        var sponsorInventory = _entity.System<SunriseInventorySystem>();
        if (ReferenceEquals(sponsorInventory, _sponsorInventory))
            return;

        // Окно пережило переподключение: выбранные позиции относятся к каталогу прежнего сервера.
        _sponsorInventory = sponsorInventory;
        _storeCatalogDirty = true;
        _selectedStoreEntry = null;
        _pendingPurchaseEntry = null;
        if (PurchaseConfirmationContent.Visible || PurchaseResultContent.Visible)
            SelectTab(_purchaseReturnTab);
    }

    private void SubscribeSponsorShopUi()
    {
        BindSponsorInventory();
        _sponsorInventory.InventoryDataChanged += OnSponsorInventoryDataChanged;
        _sponsorInventory.InventoryPurchaseResultReceived += OnSponsorInventoryPurchaseResult;
    }

    private void UnsubscribeSponsorShopUi()
    {
        _sponsorInventory.InventoryDataChanged -= OnSponsorInventoryDataChanged;
        _sponsorInventory.InventoryPurchaseResultReceived -= OnSponsorInventoryPurchaseResult;
    }

    private void RefreshSponsorShopUi()
    {
        var preloaded = !_storeCatalogDirty && _sponsorInventory.HasInventoryData;
        if (preloaded)
            RefreshStoreDetails();
        else
            RefreshStoreCatalog();

        RefreshPurchaseConfirmation();

        // Ответ на покупку мог прийти, пока окно было закрыто: состояние уже применено, остаётся показать итог.
        if (_sponsorInventory.TryTakeUnseenPurchaseResult(out var result))
            OnSponsorInventoryPurchaseResult(result);

        if (!preloaded)
            _sponsorInventory.RequestInitialData();
    }

    private void OnSponsorInventoryDataChanged()
    {
        RefreshBalance();
        RefreshStoreCatalog();
        RefreshPurchaseConfirmation();
        RefreshSponsorInfo();
    }

    private void OnSponsorInventoryPurchaseResult(SponsorInventoryPurchaseResult result)
    {
        var outcomeUnknown = !result.Success && SunriseInventoryPurchaseErrors.IsOutcomeUnknown(result.Error);

        string text;
        if (result.Success)
        {
            text = Loc.GetString("donation-terminal-inventory-purchase-success");
        }
        else if (outcomeUnknown)
        {
            text = Loc.GetString(SunriseInventoryPurchaseErrors.GetMessage(result.Error));
        }
        else
        {
            text = Loc.GetString(
                "donation-terminal-inventory-purchase-failed",
                ("reason", Loc.GetString(SunriseInventoryPurchaseErrors.GetMessage(result.Error))));
        }

        // Игрок дождался ответа на экране подтверждения: вместо строки статуса показываем экран итога.
        if (result.Success && PurchaseConfirmationContent.Visible && _pendingPurchaseEntry != null)
        {
            ClearStoreStatus();
            ShowPurchaseResult(_pendingPurchaseEntry);
            return;
        }

        var color = result.Success
            ? SciFiPalette.Accent
            : outcomeUnknown
                ? SciFiPalette.TextMuted
                : Color.Red;
        SetStoreStatus(text, color);
        SetPurchaseStatus(text, color);

        if (!result.Success)
        {
            // После определённого отказа система выдаёт новый ключ, при неизвестном исходе вернёт прежний.
            if (PurchaseConfirmationContent.Visible && _pendingPurchaseEntry != null)
                _sponsorInventory.GetPurchaseKey(_pendingPurchaseEntry.ItemId, _pendingPurchaseEntry.PackId);

            PurchaseConfirmButton.Disabled = _pendingPurchaseEntry == null || !CanBuyStoreEntry(_pendingPurchaseEntry);
            return;
        }

        // Ответ мог прийти, когда игрок уже ушёл с экрана подтверждения: тогда вкладку не трогаем.
        if (PurchaseConfirmationContent.Visible)
            SelectTab(_purchaseReturnTab);
        else
            _pendingPurchaseEntry = null;
    }

    private void SetStoreStatus(string text, Color color)
    {
        StoreStatusLabel.FontColorOverride = color;
        StoreStatusLabel.Text = text.WrapText(StoreStatusLineLength, StoreStatusLines);
        StoreStatusLabel.ToolTip = text;
        StoreStatusLabel.Visible = text.Length > 0;
    }

    // Пустая строка статуса скрыта, чтобы не отнимать высоту у сетки.
    private void ClearStoreStatus()
    {
        StoreStatusLabel.Text = string.Empty;
        StoreStatusLabel.Visible = false;
    }

    private void RefreshBalance()
    {
        var balance = _sponsorInventory.GetBalance();
        BalanceLabel.Text = balance?.ToString() ?? Loc.GetString("donation-terminal-unavailable");
    }
}
