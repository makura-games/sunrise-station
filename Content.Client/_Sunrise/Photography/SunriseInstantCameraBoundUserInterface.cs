using System.Numerics;
using Content.Client._Sunrise.CartridgeLoader.Cartridges;
using Content.Shared._Sunrise.Photography;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.CustomControls;

namespace Content.Client._Sunrise.Photography;

public sealed class SunriseInstantCameraBoundUserInterface(EntityUid owner, Enum uiKey) : BoundUserInterface(owner, uiKey)
{
    private PhotoUiFragment? _camera;

    protected override void Open()
    {
        base.Open();
        var window = this.CreateWindow<DefaultWindow>();
        window.Title = EntMan.GetComponent<MetaDataComponent>(Owner).EntityName;
        window.MinSize = new Vector2(380, 440);
        window.SetSize = new Vector2(420, 540);
        _camera = new PhotoUiFragment();
        _camera.UpdateInstantCamera(State as SunriseInstantCameraState ?? new SunriseInstantCameraState(0, TimeSpan.Zero));
        _camera.OnCapturePhoto += aim => SendMessage(new SunriseTakePhotoMessage(aim, _camera.FlashEnabled));
        window.Contents.AddChild(_camera);
    }

    protected override void UpdateState(BoundUserInterfaceState state)
    {
        base.UpdateState(state);
        if (state is SunriseInstantCameraState camera)
            _camera?.UpdateInstantCamera(camera);
    }
}
