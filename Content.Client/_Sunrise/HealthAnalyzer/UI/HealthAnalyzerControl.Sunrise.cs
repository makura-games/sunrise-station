using System.Numerics;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.MedicalScanner;
using Robust.Client.Graphics;
using Robust.Client.UserInterface.Controls;

namespace Content.Client.HealthAnalyzer.UI;

public sealed partial class HealthAnalyzerControl
{
    /* Клиентская отрисовка списка медикаментов и посторонних веществ в кровотоке для UI анализатора здоровья. */

    /// <summary>
    /// Отрисовывает список посторонних химических веществ в кровотоке с цветными индикаторами реагентов.
    /// </summary>
    /// <param name="state">Актуальное состояние UI анализатора здоровья.</param>
    private void DrawChemicals(HealthAnalyzerUiState state)
    {
        ChemicalsContainer.RemoveAllChildren();

        if (state.Reagents is not { Count: > 0 } reagents)
        {
            ChemicalsDivider.Visible = false;
            return;
        }

        ChemicalsDivider.Visible = true;

        var headerContainer = new BoxContainer
        {
            Margin = new Thickness(0, 4, 0, 2),
            Orientation = LayoutOrientation.Horizontal,
        };
        headerContainer.AddChild(CreateDiagnosticItemLabel(Loc.GetString("health-analyzer-window-chemicals-header")));
        ChemicalsContainer.AddChild(headerContainer);

        var totalReagentsVolume = 0f;
        foreach (var entry in reagents)
        {
            totalReagentsVolume += entry.Quantity.Float();
        }

        foreach (var entry in reagents)
        {
            var reagentId = entry.Reagent.Prototype;
            var reagentName = reagentId;
            var reagentColor = Color.White;

            if (_prototypes.TryIndex<ReagentPrototype>(reagentId, out var proto))
            {
                reagentName = proto.LocalizedName;
                reagentColor = proto.SubstanceColor;
            }

            var qty = entry.Quantity.Float();
            var percent = totalReagentsVolume > 0f ? qty / totalReagentsVolume * 100f : 0f;

            var rowContainer = new BoxContainer
            {
                Orientation = LayoutOrientation.Horizontal,
                VerticalAlignment = VAlignment.Center,
                Margin = new Thickness(6, 1, 0, 1),
            };

            var colorSwatch = new PanelContainer
            {
                MinSize = new Vector2(14, 14),
                MaxSize = new Vector2(14, 14),
                VerticalAlignment = VAlignment.Center,
                Margin = new Thickness(0, 0, 8, 0),
                PanelOverride = new StyleBoxFlat
                {
                    BackgroundColor = reagentColor,
                    BorderColor = Color.FromHex("#222222"),
                    BorderThickness = new Thickness(1),
                },
            };

            var itemText = Loc.GetString(
                "health-analyzer-window-chemicals-item",
                ("reagent", reagentName),
                ("quantity", qty.ToString("F1")),
                ("percent", percent.ToString("F1"))
            );

            rowContainer.AddChild(colorSwatch);
            rowContainer.AddChild(CreateDiagnosticItemLabel(itemText));
            ChemicalsContainer.AddChild(rowContainer);
        }
    }
}
