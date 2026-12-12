using Content.Client._Sunrise.Sheetlets.SciFiStyle;
using Content.Client.Stylesheets;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using static Content.Client.Stylesheets.StylesheetHelpers;

namespace Content.Client._Sunrise.Sheetlets;

/// <summary>
/// Стили окна спонсорского инвентаря в лобби.
/// </summary>
[CommonSheetlet]
public sealed class SponsorInventorySheetlet<T> : Sheetlet<T> where T : PalettedStylesheet
{
    private static readonly Color InventoryText = Color.FromHex("#D9DBE5");
    private static readonly Color InventoryTextMuted = Color.FromHex("#AEB2C5");
    private static readonly Color InventoryTextDisabled = Color.FromHex("#747783");

    public override StyleRule[] GetRules(T sheet, object config)
    {
        var panelBackground = sheet.SecondaryPalette.BackgroundLight;
        var insetBackground = sheet.SecondaryPalette.Background;
        var paletteBackground = sheet.SecondaryPalette.BackgroundLight;
        var borderSoft = sheet.SecondaryPalette.TextDark.WithAlpha(0.65f);

        return
        [
            E<PanelContainer>()
                .Class(SunriseStyleClass.SponsorInventoryContentPanel)
                .Panel(MakePanel(panelBackground, null, 8)),

            E<PanelContainer>()
                .Class(SunriseStyleClass.SponsorInventoryBagPanel)
                .Panel(MakePanel(insetBackground, null, 8)),

            E<PanelContainer>()
                .Class(SunriseStyleClass.SponsorInventoryPalettePanel)
                .Panel(MakePanel(insetBackground, null, 0)),

            E<PanelContainer>()
                .Class(SunriseStyleClass.SponsorInventoryPaletteListPanel)
                .Panel(MakePanel(paletteBackground, borderSoft, 0)),

            // Карточки палитры и вкладки «Мои предметы» оформлены одинаково.
            E<ContainerButton>()
                .Class(SunriseStyleClass.SponsorInventoryPaletteItem)
                .ParentOf(E())
                .ParentOf(E<Label>())
                .FontColor(InventoryTextMuted),

            E<ContainerButton>()
                .Class(SunriseStyleClass.SponsorInventoryPaletteItemSelected)
                .ParentOf(E())
                .ParentOf(E<Label>())
                .FontColor(InventoryText),

            E<ContainerButton>()
                .Class(SunriseStyleClass.SponsorInventoryPaletteItemUnavailable)
                .ParentOf(E())
                .ParentOf(E<Label>())
                .FontColor(InventoryTextDisabled),

            E<PanelContainer>()
                .Class(SunriseStyleClass.SponsorInventoryEntryPanel)
                .Panel(MakePanel(insetBackground, borderSoft, 8)),

            E<PanelContainer>()
                .Class(SunriseStyleClass.SponsorInventoryKindBadge)
                .Panel(MakePanel(SciFiPalette.AccentSoft, SciFiPalette.Accent, 0)),

            E<PanelContainer>()
                .Class(SunriseStyleClass.SponsorInventoryKindBadge)
                .ParentOf(E<Label>())
                .FontColor(SciFiPalette.Accent),

            E<Label>()
                .Class(SunriseStyleClass.SponsorInventoryStatePositive)
                .FontColor(sheet.PositivePalette.Text),

            E<Label>()
                .Class(SunriseStyleClass.SponsorInventoryStateWarning)
                .FontColor(sheet.NegativePalette.Text),

            RarityStripe(SunriseStyleClass.SponsorInventoryRarityStandard, SponsorInventoryPalette.RarityStandard),
            RarityLabel(SunriseStyleClass.SponsorInventoryRarityStandard, SponsorInventoryPalette.RarityStandard),
            RarityStripe(SunriseStyleClass.SponsorInventoryRarityRare, SponsorInventoryPalette.RarityRare),
            RarityLabel(SunriseStyleClass.SponsorInventoryRarityRare, SponsorInventoryPalette.RarityRare),
            RarityStripe(SunriseStyleClass.SponsorInventoryRarityMythic, SponsorInventoryPalette.RarityMythic),
            RarityLabel(SunriseStyleClass.SponsorInventoryRarityMythic, SponsorInventoryPalette.RarityMythic),
            RarityStripe(SunriseStyleClass.SponsorInventoryRarityLegendary, SponsorInventoryPalette.RarityLegendary),
            RarityLabel(SunriseStyleClass.SponsorInventoryRarityLegendary, SponsorInventoryPalette.RarityLegendary),
        ];
    }

    private static MutableSelector RarityStripe(string rarityClass, Color color)
    {
        return E<PanelContainer>()
            .Class(SunriseStyleClass.SponsorInventoryRarityStripe)
            .Class(rarityClass)
            .Panel(new StyleBoxFlat
            {
                BackgroundColor = color,
            });
    }

    private static MutableSelector RarityLabel(string rarityClass, Color color)
    {
        return E<Label>()
            .Class(rarityClass)
            .FontColor(color);
    }

    private static StyleBoxFlat MakePanel(Color background, Color? border, float margin, int borderThickness = 1)
    {
        var styleBox = new StyleBoxFlat
        {
            BackgroundColor = background,
            ContentMarginLeftOverride = margin,
            ContentMarginRightOverride = margin,
            ContentMarginTopOverride = margin,
            ContentMarginBottomOverride = margin,
        };

        if (border != null)
        {
            styleBox.BorderColor = border.Value;
            styleBox.BorderThickness = new Thickness(borderThickness);
        }

        return styleBox;
    }
}
