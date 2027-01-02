using Content.Client._Sunrise.Photography;
using Content.Shared._Sunrise.Photography;
using Robust.Client.UserInterface.CustomControls;

namespace Content.Client._Sunrise.UserInterface.CustomControls;

public sealed class PhotoPreviewWindow : DefaultWindow
{
    public PhotoPreviewWindow(PhotoLink link)
    {
        Title = Loc.GetString("photo-snapshot-preview-title");
        Contents.AddChild(new PhotoView(link, 288, immediate: true)
        {
            HorizontalExpand = true,
            VerticalExpand = true,
        });
    }
}
