using System.Linq;
using System.Numerics;
using Content.Client._Sunrise.CartridgeLoader.Cartridges;
using Content.Shared._Sunrise.Photography;
using Content.Shared._Sunrise.Silicons;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.CustomControls;

namespace Content.Client._Sunrise.Silicons;

public sealed class SiliconGalleryBoundUserInterface(EntityUid owner, Enum uiKey) : BoundUserInterface(owner, uiKey)
{
    private SiliconGalleryWindow? _window;

    protected override void Open()
    {
        base.Open();
        _window = this.CreateWindow<SiliconGalleryWindow>();
        _window.Capture += (aim, flash) => SendMessage(new SiliconSnapshotMessage(aim, flash));
        _window.Delete += reference => SendMessage(new SiliconDeletePhotoMessage(reference));
        if (State is SiliconGalleryState photos)
            _window.Populate(photos);
    }

    protected override void UpdateState(BoundUserInterfaceState state)
    {
        base.UpdateState(state);
        if (state is SiliconGalleryState photos)
            _window?.Populate(photos);
    }
}

public sealed class SiliconGalleryWindow : DefaultWindow
{
    public event Action<PhotoAim, bool>? Capture;
    public event Action<Guid>? Delete;
    private SiliconGalleryState? _state;
    private PhotoUiFragment? _fragment;

    public SiliconGalleryWindow()
    {
        MinSize = new Vector2(560, 450);
        SetSize = new Vector2(560, 670);
    }

    public void Populate(SiliconGalleryState state)
    {
        if (_fragment == null)
        {
            Title = Loc.GetString(state.IsBorg ? "ent-SunriseActionBorgSnapshot" : "ent-SunriseActionSiliconGallery");
            var fragment = new PhotoUiFragment(stationAi: !state.IsBorg);
            fragment.OnCapturePhoto += aim => Capture?.Invoke(aim, fragment.FlashEnabled);
            fragment.OnDeletePhoto += id => Delete?.Invoke(Guid.Parse(id));
            fragment.OnRequestGallery += ShowAlbum;
            Contents.AddChild(fragment);
            _fragment = fragment;
        }

        _state = state;
        ShowAlbum();
    }

    private void ShowAlbum()
    {
        if (_fragment == null || _state == null)
            return;

        var capacity = _state.IsBorg ? SiliconGalleryState.BorgCapacity : SiliconGalleryState.AiCapacity;
        _fragment.UpdateSiliconCamera(_state.Photos.Count, capacity, _state.Shared != null, _state.Failed);
        var shared = _fragment.ShowingShared ? _state.Shared : null;
        var local = _state.IsBorg && shared == null;
        var photos = shared ?? _state.Photos;
        _fragment.UpdateGallery(
            photos.Select(p => (new PhotoEntry(p.Link, p.Timestamp), local ? null : p.Author)),
            photos.Count,
            local ? SiliconGalleryState.BorgCapacity : SiliconGalleryState.AiCapacity,
            Loc.GetString(local ? "station-ai-gallery-hint" : "station-ai-gallery-empty"),
            readOnly: shared != null);
    }
}
