using System.Numerics;
using Content.Shared._Sunrise.Photography;
using Robust.Client.Graphics;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._Sunrise.Photography;

internal sealed class PhotoThumbnail : ContainerButton
{
    public readonly PhotoLink Link;

    public PhotoThumbnail(PhotoLink link, int size)
    {
        Link = link;
        Margin = new Thickness(0, 4);
        HorizontalAlignment = HAlignment.Center;
        DefaultCursorShape = CursorShape.Hand;
        var border = new PanelContainer
        {
            HorizontalExpand = true,
            PanelOverride = new StyleBoxFlat
            {
                BackgroundColor = Color.Transparent,
                BorderColor = Color.Transparent,
                BorderThickness = new Thickness(2)
            }
        };

        var textureRect = new PhotoView(link, size)
        {
            HorizontalExpand = true,
        };

        border.AddChild(textureRect);
        AddChild(border);

        OnPressed += _ => IoCManager.Resolve<IEntityManager>().System<PhotoPreviewSystem>().OpenImage(Link);

        OnMouseEntered += _ =>
        {
            if (border.PanelOverride is StyleBoxFlat style)
            {
                style.BorderColor = Color.White.WithAlpha(0.4f);
            }
        };

        OnMouseExited += _ =>
        {
            if (border.PanelOverride is StyleBoxFlat style)
            {
                style.BorderColor = Color.Transparent;
            }
        };
    }
}
