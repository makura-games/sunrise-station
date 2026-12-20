using System.Numerics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._Sunrise.Options.UI;

/// <summary>
/// Строка настроек с обрезаемой по ширине подписью и полем ввода, измеряемыми в пределах правой панели.
/// Первый дочерний элемент — подпись, второй — поле или группа полей.
/// </summary>
public sealed class SettingsRow : Container
{
    private const float Separation = 12;
    private const float MaximumLabelWidth = 340;
    private const float PreferredWidth = 760;

    protected override Vector2 MeasureOverride(Vector2 availableSize)
    {
        if (ChildCount != 2)
            return base.MeasureOverride(availableSize);

        // Желаемая ширина не должна превращать доступное место экрана в минимальный размер окна.
        var width = float.IsFinite(availableSize.X) ? Math.Min(availableSize.X, PreferredWidth) : PreferredWidth;
        var labelWidth = Math.Min(MaximumLabelWidth, Math.Max(0, width - Separation) * 0.45f);
        GetChild(0).Measure(new Vector2(labelWidth, availableSize.Y));
        GetChild(1).Measure(new Vector2(Math.Max(0, width - labelWidth - Separation), availableSize.Y));
        return new Vector2(width, Math.Max(GetChild(0).DesiredSize.Y, GetChild(1).DesiredSize.Y));
    }

    protected override Vector2 ArrangeOverride(Vector2 finalSize)
    {
        if (ChildCount != 2)
            return base.ArrangeOverride(finalSize);

        var labelWidth = Math.Min(MaximumLabelWidth, Math.Max(0, finalSize.X - Separation) * 0.45f);
        GetChild(0).Arrange(UIBox2.FromDimensions(Vector2.Zero, new Vector2(labelWidth, finalSize.Y)));
        var inputX = Math.Min(finalSize.X, labelWidth + Separation);
        var inputHeight = Math.Min(finalSize.Y, GetChild(1).DesiredSize.Y);
        GetChild(1)
            .Arrange(UIBox2.FromDimensions(new Vector2(inputX, (finalSize.Y - inputHeight) / 2),
                new Vector2(finalSize.X - inputX, inputHeight)));
        return finalSize;
    }
}
