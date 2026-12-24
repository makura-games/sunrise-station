using Content.Client.Resources;
using Content.Client.Stylesheets;
using Content.Client.Stylesheets.Fonts;
using Content.Client.Stylesheets.SheetletConfigs;
using Content.Client.Stylesheets.Sheetlets;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using static Content.Client.Stylesheets.StylesheetHelpers;

namespace Content.Client._Sunrise.Modsuit.UI;

/// <summary>
/// Вид ячеек и карточки модуля на панели модульного костюма.
/// </summary>
[CommonSheetlet]
public sealed class ModsuitSheetlet<T> : Sheetlet<T> where T : PalettedStylesheet, IButtonConfig
{
    private const float FrameWidth = 2f;

    public override StyleRule[] GetRules(T sheet, object config)
    {
        // Рамка рисуется самой кнопкой, а подложка лежит внутри с отступом на её толщину.
        var frame = StyleBoxHelpers.BaseStyleBox(sheet);
        frame.SetPadding(StyleBox.Margin.All, 0f);
        frame.SetContentMarginOverride(StyleBox.Margin.All, FrameWidth);

        var fill = StyleBoxHelpers.BaseStyleBox(sheet);
        fill.SetPadding(StyleBox.Margin.All, 0f);
        fill.SetContentMarginOverride(StyleBox.Margin.All, 0f);

        var stat = new StyleBoxFlat(sheet.SecondaryPalette.Background);
        stat.SetContentMarginOverride(StyleBox.Margin.Horizontal, 6f);
        stat.SetContentMarginOverride(StyleBox.Margin.Vertical, 1f);

        var coreIcon = ResCache.GetResource<RSIResource>("/Textures/_Sunrise/Modsuits/cores.rsi").RSI["plasma"].Frame0;

        return
        [
            // Рамка ячейки
            E<ModsuitCell>().Box(frame).Modulate(sheet.SecondaryPalette.BackgroundLight),
            E<ModsuitCell>().Class(ModsuitCell.StyleClassDeployed).Modulate(sheet.PrimaryPalette.Element),
            E<ModsuitCell>().PseudoHovered().Modulate(sheet.PrimaryPalette.HoveredElement),
            E<ModsuitCell>().PseudoPressed().Modulate(sheet.PrimaryPalette.PressedElement),
            E<ModsuitCell>().Class(StyleClass.Positive).Modulate(sheet.PositivePalette.Element),
            E<ModsuitCell>().Class(StyleClass.Positive).PseudoHovered().Modulate(sheet.PositivePalette.HoveredElement),
            E<ModsuitCell>().Class(StyleClass.Negative).Modulate(sheet.NegativePalette.Element),
            E<ModsuitCell>().Class(StyleClass.Negative).PseudoHovered().Modulate(sheet.NegativePalette.HoveredElement),
            E<ModsuitCell>().Class(StyleClass.Highlight).Modulate(sheet.HighlightPalette.Element),
            E<ModsuitCell>().Class(StyleClass.Highlight).PseudoHovered().Modulate(sheet.HighlightPalette.HoveredElement),

            // Подложка ячейки
            E<PanelContainer>()
                .Class(ModsuitCell.StyleClassFill)
                .Panel(fill)
                .Modulate(sheet.SecondaryPalette.BackgroundDark),
            E<PanelContainer>()
                .Class(ModsuitCell.StyleClassFill)
                .Class(ModsuitCell.StyleClassDeployed)
                .Panel(fill)
                .Modulate(sheet.PrimaryPalette.BackgroundDark),
            E<PanelContainer>()
                .Class(ModsuitCell.StyleClassFill)
                .Class(StyleClass.Positive)
                .Panel(fill)
                .Modulate(sheet.PositivePalette.BackgroundDark),
            E<PanelContainer>()
                .Class(ModsuitCell.StyleClassFill)
                .Class(StyleClass.Negative)
                .Panel(fill)
                .Modulate(sheet.NegativePalette.BackgroundDark),

            // Содержимое ячейки
            E<SpriteView>().Class(ModsuitCell.StyleClassGhost).Modulate(Color.White.WithAlpha(0.5f)),
            E<Label>().Class(ModsuitCell.StyleClassCounter).Font(sheet.BaseFont.GetFont(10, FontKind.Bold)),
            E<TextureRect>().Class(ModsuitCell.StyleClassPlaceholder).Modulate(sheet.SecondaryPalette.Element),
            E<TextureRect>()
                .Class(ModsuitCell.StyleClassPlaceholderModule)
                .Prop(TextureRect.StylePropertyTexture, ResCache.GetTexture("/Textures/Interface/VerbIcons/plus.svg.192dpi.png")),
            E<TextureRect>()
                .Class(ModsuitCell.StyleClassPlaceholderBattery)
                .Prop(TextureRect.StylePropertyTexture, ResCache.GetTexture("/Textures/Interface/VerbIcons/zap.svg.192dpi.png")),
            E<TextureRect>()
                .Class(ModsuitCell.StyleClassPlaceholderCore)
                .Prop(TextureRect.StylePropertyTexture, coreIcon),

            // Карточка модуля
            E<PanelContainer>().Class(ModsuitModuleInfo.StyleClassStat).Panel(stat),
        ];
    }
}
