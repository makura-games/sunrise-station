using Content.Client._Sunrise.Sheetlets.SciFiStyle;
using Content.Shared._Sunrise.Helpers;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Utility;

namespace Content.Client._Sunrise.Sponsor;

public sealed partial class SponsorWindow
{
    private const int PurchaseTextMaxLineLength = 34;
    private const int PurchaseTextMaxLines = 2;

    private void ShowPurchaseConfirmation(SponsorStoreEntry entry)
    {
        var sameAttempt = _sponsorInventory.HasUnresolvedPurchase(entry.ItemId, entry.PackId);

        // Ответ сервера не несёт ключа, поэтому до ответа на отправленную покупку другую начинать нельзя.
        if (_sponsorInventory.PurchaseInFlight && !sameAttempt)
        {
            SetStoreStatus(
                Loc.GetString(
                    "donation-terminal-inventory-purchase-failed",
                    ("reason", Loc.GetString("donation-terminal-inventory-purchase-error-busy"))),
                SciFiPalette.TextMuted);
            return;
        }

        // Ключ идемпотентности живёт до завершения покупки: незавершённая попытка той же позиции продолжается с прежним ключом.
        _pendingPurchaseEntry = entry;
        _sponsorInventory.GetPurchaseKey(entry.ItemId, entry.PackId);

        _purchaseReturnTab = _selectedTab;
        StoreStatusLabel.Text = string.Empty;
        SetPurchaseStatus(string.Empty, SciFiPalette.Accent);

        MainContent.Visible = false;
        ShopContent.Visible = false;
        SubscriptionsContent.Visible = false;
        SubscriptionDetailsContent.Visible = false;
        PurchaseConfirmationContent.Visible = true;
        Footer.Text = Loc.GetString("donation-terminal-footer-purchase");

        RefreshPurchaseConfirmation();
    }

    private void HidePurchaseConfirmation()
    {
        SelectTab(_purchaseReturnTab);
    }

    // Неотправленная попытка отменяется вместе с экраном, отправленная ждёт ответа со своим ключом в системе.
    private void LeavePurchaseConfirmation()
    {
        _sponsorInventory.CancelPurchaseAttempt();
        _pendingPurchaseEntry = null;
    }

    private void RefreshPurchaseConfirmation()
    {
        if (!PurchaseConfirmationContent.Visible || _pendingPurchaseEntry == null)
            return;

        // Снимок позиции устаревает: предмет могли купить на сайте или мог прийти новый каталог.
        _pendingPurchaseEntry = RebuildStoreEntry(_pendingPurchaseEntry) ?? _pendingPurchaseEntry;

        var entry = _pendingPurchaseEntry;
        PurchasePreviewHost.RemoveAllChildren();
        PurchaseNameLabel.Text = entry.Name.WrapText(PurchaseTextMaxLineLength, PurchaseTextMaxLines);
        PurchaseNameLabel.ToolTip = entry.Name;
        SetCurrencyPriceRow(PurchasePriceLabel, PurchasePriceIcon, PurchasePriceValueLabel, entry.Price);
        AddStoreEntryPreview(PurchasePreviewHost, entry, PurchasePreviewSize);

        PurchasePackWarningLabel.Visible = entry.PartiallyOwned;
        if (entry.PartiallyOwned)
        {
            PurchasePackWarningLabel.SetMessage(
                FormattedMessage.FromUnformatted(Loc.GetString(
                    "donation-terminal-purchase-pack-owned-warning",
                    ("owned", entry.OwnedItemCount),
                    ("total", entry.TotalItemCount))),
                SciFiPalette.Accent);
        }

        var balance = _sponsorInventory.GetBalance();
        var afterBalance = balance - entry.Price;

        var totalText = Loc.GetString("donation-terminal-purchase-total", ("price", entry.Price));
        var balanceText = Loc.GetString(
            "donation-terminal-purchase-balance",
            ("balance", balance?.ToString() ?? Loc.GetString("donation-terminal-unavailable")));
        var afterBalanceText = Loc.GetString(
            "donation-terminal-purchase-after-balance",
            ("balance", afterBalance?.ToString() ?? Loc.GetString("donation-terminal-unavailable")));
        SetPurchaseDetailsValue(PurchaseTotalLabel, totalText);
        SetPurchaseDetailsValue(PurchaseBalanceLabel, balanceText);
        SetPurchaseDetailsValue(PurchaseAfterBalanceLabel, afterBalanceText);

        PurchaseConfirmButton.Disabled = !CanBuyStoreEntry(entry) || _sponsorInventory.PurchaseInFlight;
    }

    private void ConfirmPendingPurchase()
    {
        if (_pendingPurchaseEntry == null || _sponsorInventory.PurchaseInFlight)
            return;

        if (!CanBuyStoreEntry(_pendingPurchaseEntry))
        {
            var reason = _pendingPurchaseEntry.Owned
                ? Loc.GetString("donation-terminal-inventory-already-owned")
                : Loc.GetString("donation-terminal-inventory-not-enough-balance");
            SetPurchaseStatus(reason, Color.Red);
            return;
        }

        PurchaseConfirmButton.Disabled = true;
        SetPurchaseStatus(
            Loc.GetString("donation-terminal-inventory-purchase-sent"),
            SciFiPalette.TextMuted);
        _sponsorInventory.PurchaseInventoryItem(
            _pendingPurchaseEntry.ItemId,
            _pendingPurchaseEntry.PackId,
            _sponsorInventory.GetPurchaseKey(_pendingPurchaseEntry.ItemId, _pendingPurchaseEntry.PackId));
    }

    private void ShowPurchaseResult(SponsorStoreEntry entry)
    {
        LeavePurchaseConfirmation();
        SetPurchaseStatus(string.Empty, SciFiPalette.Accent);

        MainContent.Visible = false;
        ShopContent.Visible = false;
        SubscriptionsContent.Visible = false;
        SubscriptionDetailsContent.Visible = false;
        PurchaseConfirmationContent.Visible = false;
        PurchaseResultContent.Visible = true;
        Footer.Text = Loc.GetString("donation-terminal-footer-purchase-result");

        PurchaseResultPreviewHost.RemoveAllChildren();
        AddStoreEntryPreview(PurchaseResultPreviewHost, entry, PurchasePreviewSize);
        PurchaseResultNameLabel.Text = entry.Name.WrapText(PurchaseTextMaxLineLength, PurchaseTextMaxLines);
        PurchaseResultNameLabel.ToolTip = entry.Name;

        var description = entry.Kind == SponsorStoreEntryKind.Pack
            ? Loc.GetString("donation-terminal-purchase-result-pack", ("count", entry.TotalItemCount))
            : Loc.GetString("donation-terminal-purchase-result-item");
        PurchaseResultDescriptionLabel.SetMessage(FormattedMessage.FromUnformatted(description), SciFiPalette.Text);
    }

    private void SetPurchaseStatus(string text, Color color)
    {
        PurchaseStatusLabel.SetMessage(FormattedMessage.FromUnformatted(text), color);
    }

    private void SetPurchaseDetailsValue(Label label, string text)
    {
        label.Text = text.TruncateWithEllipsis(PurchaseDetailsLineLength);
        label.ToolTip = text;
    }
}
