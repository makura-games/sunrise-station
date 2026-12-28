using Content.Client.UserInterface.Systems.Hands.Controls;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Prototypes;

namespace Content.Client._Sunrise.UserInterface.Systems.Hands;

/// <summary>
/// Отвечает за отображение прототипа предмета в пустой руке.
/// </summary>
public sealed class HandSlotPreviewSystem : EntitySystem
{
    private static readonly Color PreviewTint = Color.DarkGray.WithAlpha(0.65f);

    /// <summary>
    /// Отвязывает предыдущий предмет от кнопки и показывает затемнённую иконку прототипа.
    /// </summary>
    public void ShowPreview(HandButton button, EntProtoId prototype)
    {
        if (button.Entity != null)
            button.SetEntity(null);

        // При перестроении панели спрайт создаётся заново, поэтому затемняем только само превью.
        button.SetPrototype(prototype, fade: false);
        foreach (var child in button.Children)
        {
            if (child is not EntityPrototypeView preview)
                continue;

            preview.Modulate = PreviewTint;
            break;
        }
    }
}
