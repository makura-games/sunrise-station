using Content.Shared._Sunrise.Photography;
using System.Numerics;
using Robust.Client.Graphics;
using Robust.Client.Player;
using Robust.Client.State;
using Robust.Shared.Enums;
using Content.Client.Viewport;
using Robust.Client.UserInterface;

namespace Content.Client._Sunrise.CartridgeLoader.Cartridges;

public sealed partial class PhotoCaptureOverlay : Overlay
{
    [Dependency] private IPlayerManager _playerManager = default!;
    [Dependency] private IStateManager _stateManager = default!;
    [Dependency] private IEyeManager _eyeManager = default!;
    [Dependency] private IEntityManager _entityManager = default!;

    public override OverlaySpace Space => OverlaySpace.ScreenSpace;

    public PhotoCaptureOverlay()
    {
        IoCManager.InjectDependencies(this);
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        if (_stateManager.CurrentState is not IMainViewportState viewportState)
            return;

        if (args.Viewport.Eye != _eyeManager.CurrentEye)
            return;

        var screenHandle = args.ScreenHandle;
        var viewportControl = (Control)viewportState.Viewport;

        if (_playerManager.LocalEntity is not { } player)
            return;

        if (_entityManager.GetComponent<TransformComponent>(player).MapUid == null)
            return;

        var distance = _entityManager.System<PhotoOverlaySystem>().Distance;
        var framing = _entityManager.System<PhotoFraming>();
        var target = framing.TryGetAiEye(player, out var eye, out _)
            ? _entityManager.System<SharedTransformSystem>().GetWorldPosition(eye)
            : framing.GetCameraPosition(player, distance);
        var center = _eyeManager.WorldToScreen(target);
        var scale = Vector2.Distance(center, _eyeManager.WorldToScreen(target + Vector2.UnitX));
        if (scale < 1)
            return;

        var size = new Vector2(PhotoSnapshot.Side * scale);
        var rect = UIBox2.FromDimensions(center - size / 2, size);
        DrawFrame(screenHandle, viewportControl.GlobalPixelRect, rect);
    }

    private static void DrawFrame(DrawingHandleScreen screenHandle, UIBox2 vpRect, UIBox2 rect)
    {
        var color = Color.Black.WithAlpha(0.5f);

        screenHandle.DrawRect(new UIBox2(vpRect.Left, vpRect.Top, vpRect.Right, rect.Top), color);
        screenHandle.DrawRect(new UIBox2(vpRect.Left, rect.Bottom, vpRect.Right, vpRect.Bottom), color);
        screenHandle.DrawRect(new UIBox2(vpRect.Left, rect.Top, rect.Left, rect.Bottom), color);
        screenHandle.DrawRect(new UIBox2(rect.Right, rect.Top, vpRect.Right, rect.Bottom), color);

        screenHandle.DrawRect(rect, Color.Red.WithAlpha(0.3f), false);
        var borderThickness = 2f;
        screenHandle.DrawRect(new UIBox2(rect.Left, rect.Top, rect.Right, rect.Top + borderThickness), Color.Red);
        screenHandle.DrawRect(new UIBox2(rect.Left, rect.Bottom - borderThickness, rect.Right, rect.Bottom), Color.Red);
        screenHandle.DrawRect(new UIBox2(rect.Left, rect.Top, rect.Left + borderThickness, rect.Bottom), Color.Red);
        screenHandle.DrawRect(new UIBox2(rect.Right - borderThickness, rect.Top, rect.Right, rect.Bottom), Color.Red);
    }
}
