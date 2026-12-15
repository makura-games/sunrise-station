using Content.Client._Sunrise.Sheetlets;
using Content.Client._Sunrise.Sheetlets.SciFiStyle;
using Content.Client._Sunrise.SponsorInventory;
using Content.Sunrise.Interfaces.Shared;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._Sunrise.Sponsor;

/// <summary>
/// Подписи и оформление позиций витрины, общие для карточек и панели подробностей.
/// </summary>
internal static class SponsorStoreUiText
{
    private static readonly SponsorInventoryRarity[] Rarities =
    [
        SponsorInventoryRarity.Standard,
        SponsorInventoryRarity.Rare,
        SponsorInventoryRarity.Mythic,
        SponsorInventoryRarity.Legendary,
    ];

    /// <summary>
    /// Чем игрок уже владеет по позиции; пустая строка, если сказать нечего.
    /// </summary>
    /// <param name="playtime">Наигранное и требуемое время, если сервер его сообщил.</param>
    public static string GetStateText(SponsorStoreEntry entry, SponsorPlaytimeProgress? playtime)
    {
        switch (entry.State)
        {
            case SponsorStoreOwnershipState.Owned:
                return Loc.GetString("donation-terminal-owned-short");

            case SponsorStoreOwnershipState.Subscription:
                return Loc.GetString("donation-terminal-shop-state-subscription");

            case SponsorStoreOwnershipState.Temporary:
                return entry.AvailableUntil is { } until
                    ? Loc.GetString(
                        "donation-terminal-shop-state-temporary",
                        ("date", SponsorInventoryUiText.FormatDate(until)))
                    : Loc.GetString("donation-terminal-shop-state-temporary-no-date");

            case SponsorStoreOwnershipState.Suspended:
                return SponsorInventoryUiText.GetSuspendedText(entry.PlaytimeLocked, playtime);
        }

        // Справочная метка: предмет выдаётся подпиской, которой у игрока сейчас нет.
        return entry.IncludedInTiers.Length > 0
            ? Loc.GetString("donation-terminal-shop-state-included")
            : string.Empty;
    }

    public static void ApplyState(Label label, SponsorStoreEntry entry, SponsorPlaytimeProgress? playtime)
    {
        var text = GetStateText(entry, playtime);
        label.Text = text;
        label.Visible = text.Length > 0;
        label.RemoveStyleClass(SunriseStyleClass.SponsorInventoryStatePositive);
        label.RemoveStyleClass(SunriseStyleClass.SponsorInventoryStateWarning);
        label.FontColorOverride = null;

        switch (entry.State)
        {
            case SponsorStoreOwnershipState.None:
                label.FontColorOverride = SciFiPalette.TextMuted;
                break;

            case SponsorStoreOwnershipState.Suspended:
                label.AddStyleClass(SunriseStyleClass.SponsorInventoryStateWarning);
                break;

            default:
                label.AddStyleClass(SunriseStyleClass.SponsorInventoryStatePositive);
                break;
        }
    }

    /// <summary>
    /// Фон карточки витрины: выбор и наведение показываются заливкой, рамка не меняется.
    /// </summary>
    public static StyleBoxFlat CreateCardStyle(bool selected, bool hovered)
    {
        var background = SciFiPalette.PanelBackgroundDark.WithAlpha(0.6f);
        if (selected)
            background = SciFiPalette.AccentSoft;
        else if (hovered)
            background = SciFiPalette.SlotBackground;

        return new StyleBoxFlat
        {
            BackgroundColor = background,
            BorderColor = SciFiPalette.BorderDim,
            BorderThickness = new Thickness(1),
        };
    }

    /// <summary>
    /// Вешает на рамку или подпись класс стиля редкости, снимая прежний.
    /// </summary>
    public static void ApplyRarity(Control control, SponsorInventoryRarity rarity)
    {
        foreach (var known in Rarities)
        {
            control.RemoveStyleClass(SponsorInventoryPalette.GetRarityStyleClass(known));
        }

        control.AddStyleClass(SponsorInventoryPalette.GetRarityStyleClass(rarity));
    }
}
