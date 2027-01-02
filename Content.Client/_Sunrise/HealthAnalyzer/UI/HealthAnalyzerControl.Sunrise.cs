using System.Linq; 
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
    /// Отрисовывает список посторонних химических веществ в кровотоке с цветовыми индикаторами реагентов.
    /// </summary>
    /// <param name="state">Актуальное состояние UI анализатора здоровья.</param>
    private void DrawChemicals(HealthAnalyzerUiState state)
    {
        ChemicalsContainer.RemoveAllChildren();

        if (!state.ShowReagents)
        {
            ChemicalsDivider.Visible = false;
            ChemicalsContainer.Visible = false;
            return;
        }

        ChemicalsDivider.Visible = true;
        ChemicalsContainer.Visible = true;

        var headerLabel = CreateDiagnosticItemLabel(Loc.GetString("health-analyzer-window-chemicals-header"));
        headerLabel.Margin = new Thickness(0, 2, 0, 6);
        ChemicalsContainer.AddChild(headerLabel);

        if (state.Reagents is not { Count: > 0 } reagents)
        {
            var emptyLabel = CreateDiagnosticItemLabel(Loc.GetString("health-analyzer-window-chemicals-none"));
            emptyLabel.StyleClasses.Add("LabelSubText");
            emptyLabel.Margin = new Thickness(4, 0, 0, 2);
            ChemicalsContainer.AddChild(emptyLabel);
            return;
        }

        var sortedReagents = reagents
            .OrderByDescending(r => r.Quantity)
            .ToList();

        var totalReagentsVolume = 0f;
        foreach (var entry in sortedReagents)
        {
            totalReagentsVolume += entry.Quantity.Float();
        }

        foreach (var entry in sortedReagents)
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
                Margin = new Thickness(4, 2, 4, 2),
            };

            var colorStripe = new PanelContainer
            {
                MinSize = new Vector2(5, 16),
                MaxSize = new Vector2(5, 16),
                VerticalAlignment = VAlignment.Center,
                Margin = new Thickness(0, 0, 8, 0),
                PanelOverride = new StyleBoxFlat
                {
                    BackgroundColor = reagentColor,
                    BorderColor = Color.FromHex("#1A1A1A"),
                    BorderThickness = new Thickness(1),
                },
            };

            var nameLabel = CreateDiagnosticItemLabel(reagentName);
            nameLabel.HorizontalExpand = true;
            nameLabel.ClipText = true;
            nameLabel.Margin = new Thickness(0, 0, 8, 0);

            var amountLabel = CreateDiagnosticItemLabel(
                Loc.GetString(
                    "health-analyzer-window-chemicals-amount",
                    ("quantity", qty.ToString("F1")),
                    ("percent", MathF.Round(percent))
                )
            );
            amountLabel.StyleClasses.Add("LabelSubText");
            amountLabel.HorizontalAlignment = HAlignment.Right;

            rowContainer.AddChild(colorStripe);
            rowContainer.AddChild(nameLabel);
            rowContainer.AddChild(amountLabel);
            ChemicalsContainer.AddChild(rowContainer);
        }
    }
}
