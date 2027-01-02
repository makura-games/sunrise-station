using Content.Shared._Sunrise.SunriseCCVars;
using Robust.Shared.Configuration;
using Robust.Shared.Timing;
using Content.Shared._Sunrise.Photography;
using Robust.Client.Graphics;

namespace Content.Client._Sunrise.CartridgeLoader.Cartridges;

public sealed partial class PhotoOverlaySystem : EntitySystem
{
    [Dependency] private IOverlayManager _overlayManager = default!;

    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IEyeManager _eyes = default!;

    public float Distance { get; set; } = PhotoAim.DefaultDistance;
    public PhotoAim Aim => new(Distance, -_eyes.CurrentEye.Rotation.Theta);

    // Интервал между снимками общий для всех КПК игрока. Закрытие окна его не сбрасывает.
    private TimeSpan _readyAt;
    internal TimeSpan Remaining => _readyAt - _timing.RealTime;

    internal bool TryBeginCapture()
    {
        if (Remaining > TimeSpan.Zero)
            return false;

        _readyAt = _timing.RealTime + TimeSpan.FromMilliseconds(Math.Max(1, _cfg.GetCVar(SunriseCCVars.PhotoIntervalMs)));
        return true;
    }

    private PhotoCaptureOverlay? _overlay;
    public bool OverlayEnabled { get; private set; }

    public override void Initialize()
    {
        base.Initialize();
        _overlay = new PhotoCaptureOverlay();
    }

    public void SetOverlayEnabled(bool enabled)
    {
        OverlayEnabled = enabled;

        if (enabled)
        {
            if (!_overlayManager.HasOverlay<PhotoCaptureOverlay>())
                _overlayManager.AddOverlay(_overlay!);
        }
        else
        {
            _overlayManager.RemoveOverlay<PhotoCaptureOverlay>();
        }
    }

    public override void Shutdown()
    {
        base.Shutdown();
        _overlayManager.RemoveOverlay<PhotoCaptureOverlay>();
    }
}
