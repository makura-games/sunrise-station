using Content.Server._Sunrise.Photography;
using Content.Shared.CartridgeLoader;
using Content.Shared._Sunrise.CartridgeLoader.Cartridges;

namespace Content.Server._Sunrise.CartridgeLoader.Cartridges;

public sealed partial class PhotoCartridgeSystem : EntitySystem
{
    [Dependency] private PhotoCaptureSystem _capture = default!;
    [Dependency] private CartridgeLoaderSystem _cartridgeLoader = default!;
    [Dependency] private PhotoStoreSystem _store = default!;
    [Dependency] private PhotoGallerySystem _photoGallery = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<PhotoCartridgeComponent, CartridgeMessageEvent>(OnUiMessage);
        SubscribeLocalEvent<PhotoCartridgeComponent, CartridgeUiReadyEvent>(OnUiReady);
    }

    private void OnUiMessage(EntityUid uid, PhotoCartridgeComponent component, CartridgeMessageEvent args)
    {
        if (args is not PhotoUiMessageEvent photoMessage)
            return;

        var loaderUid = GetEntity(args.LoaderUid);
        if (loaderUid == EntityUid.Invalid || !_photoGallery.CanUseGallery(args.User, uid, loaderUid))
            return;

        switch (photoMessage.Action)
        {
            case PhotoUiAction.CapturePhoto:
                if (_capture.IsCoolingDown(args.User))
                    return;

                if (photoMessage.Aim is not { Valid: true } aim ||
                    !_capture.TryCapture(loaderUid, args.User, uid, aim))
                {
                    _capture.NotifyFailure(args.User);
                    return;
                }

                _capture.PlayShutter(loaderUid, component.FlashEnabled, component);
                UpdateUiState(uid, loaderUid, component);
                break;
            case PhotoUiAction.RequestGallery:
                UpdateUiState(uid, loaderUid, component);
                break;
            case PhotoUiAction.DeletePhoto:
                HandleDeletePhoto(uid, component, loaderUid, photoMessage.PhotoId);
                break;
            case PhotoUiAction.ToggleFlash:
                if (photoMessage.FlashEnabled.HasValue)
                {
                    component.FlashEnabled = photoMessage.FlashEnabled.Value;
                    UpdateUiState(uid, loaderUid, component);
                }
                break;
        }
    }

    private void HandleDeletePhoto(EntityUid uid, PhotoCartridgeComponent component, EntityUid loaderUid, string? photoId)
    {
        if (!Guid.TryParse(photoId, out var reference))
            return;

        var entry = _photoGallery.Gallery(uid).Find(photo => photo.Link.Reference == reference);
        if (entry == default)
            return;

        _store.Release(entry.Link);

        UpdateUiState(uid, loaderUid, component);
    }

    private void OnUiReady(Entity<PhotoCartridgeComponent> ent, ref CartridgeUiReadyEvent args)
    {
        var (uid, component) = ent;
        UpdateUiState(uid, args.Loader, component);
    }

    private void UpdateUiState(EntityUid uid, EntityUid loaderUid, PhotoCartridgeComponent component, string? errorMessage = null)
    {
        var state = new PhotoUiState(
            photos: _photoGallery.Gallery(uid),
            capacity: _photoGallery.Capacity,
            cameraReady: _capture.CaptureEnabled && _store.Count(uid) < _photoGallery.Capacity,
            flashEnabled: component.FlashEnabled,
            errorMessage: errorMessage
        );
        _cartridgeLoader.UpdateCartridgeUiState(loaderUid, state);
    }

}
