using Content.Shared._Sunrise.Photography;
using Content.Client.UserInterface.Fragments;
using Content.Shared.CartridgeLoader;
using Content.Shared._Sunrise.CartridgeLoader.Cartridges;
using Robust.Client.UserInterface;

namespace Content.Client._Sunrise.CartridgeLoader.Cartridges;

public sealed partial class PhotoUi : UIFragment
{
    private PhotoUiFragment? _fragment;

    public override Control GetUIFragmentRoot()
    {
        return _fragment!;
    }

    public override void Setup(BoundUserInterface userInterface, EntityUid? fragmentOwner)
    {
        _fragment = new PhotoUiFragment();

        _fragment.OnCapturePhoto += aim =>
            SendPhotoMessage(PhotoUiAction.CapturePhoto, userInterface, aim: aim);
        _fragment.OnRequestGallery += () =>
            SendPhotoMessage(PhotoUiAction.RequestGallery, userInterface);

        _fragment.OnDeletePhoto += photoId =>
            SendPhotoMessage(PhotoUiAction.DeletePhoto, userInterface, photoId: photoId);

        _fragment.OnToggleFlash += flashEnabled =>
            SendPhotoMessage(PhotoUiAction.ToggleFlash, userInterface, flashEnabled: flashEnabled);
    }

    public override void UpdateState(BoundUserInterfaceState state)
    {
        if (state is not PhotoUiState photoState)
            return;

        _fragment?.UpdateState(photoState);
    }

    private void SendPhotoMessage(
        PhotoUiAction action,
        BoundUserInterface userInterface,
        string? photoId = null,
        bool? flashEnabled = null,
        PhotoAim? aim = null)
    {
        var photoMessage = new PhotoUiMessageEvent(action, photoId, flashEnabled, aim);
        var message = new CartridgeUiMessage(photoMessage);
        userInterface.SendMessage(message);
    }
}
