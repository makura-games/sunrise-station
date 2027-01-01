using Content.Shared.Silicons.StationAi;
using Robust.Shared.Audio.Systems;
using Content.Shared._Sunrise.CartridgeLoader.Cartridges;
using Content.Shared._Sunrise.Photography;
using Content.Shared._Sunrise.SunriseCCVars;
using Content.Shared.GameTicking;
using Content.Shared.Popups;
using Robust.Shared.Player;
using Robust.Server.Player;
using Robust.Shared.Configuration;
using Robust.Shared.Network;
using Robust.Shared.Timing;

namespace Content.Server._Sunrise.Photography;

/// <summary>
/// Разрешает только съёмку собственным устройством.
/// </summary>
public sealed partial class PhotoCaptureSystem : EntitySystem
{
    [Dependency] private StationAiVisionSystem _vision = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IPlayerManager _players = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private PhotoStoreSystem _store = default!;
    [Dependency] private PhotoGallerySystem _photoGallery = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private PhotoFraming _framing = default!;
    [Dependency] private PhotoSceneBuilder _builder = default!;

    private readonly Dictionary<NetUserId, (TimeSpan Until, int Attempts)> _attempts = new();
    private readonly Dictionary<NetUserId, TimeSpan> _nextCapture = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<RoundRestartCleanupEvent>(OnCleanup);
    }

    private void OnCleanup(RoundRestartCleanupEvent args)
    {
        _attempts.Clear();
        _nextCapture.Clear();
    }

    internal bool BeginAttempt(EntityUid user)
    {
        if (!_players.TryGetSessionByEntity(user, out var session))
            return false;

        var now = _timing.RealTime;
        var budget = _attempts.GetValueOrDefault(session.UserId);
        if (budget.Until <= now)
            budget = (now + TimeSpan.FromSeconds(1), 0);
        if (budget.Attempts >= 8)
            return false;
        _attempts[session.UserId] = (budget.Until, budget.Attempts + 1);
        return true;
    }

    internal void PlayShutter(EntityUid device, bool flash, PhotoCartridgeComponent? settings = null)
    {
        if (flash)
            Spawn(settings?.FlashEffect ?? PhotoCartridgeComponent.DefaultFlash, _transform.GetMapCoordinates(device));
        _audio.PlayPvs(settings?.Sound ?? PhotoCartridgeComponent.DefaultSound, device);
    }

    internal bool IsCoolingDown(EntityUid user) =>
        _players.TryGetSessionByEntity(user, out var session) &&
        _nextCapture.TryGetValue(session.UserId, out var next) && next > _timing.RealTime;

    internal void NotifyFailure(EntityUid user)
    {
        _popup.PopupEntity(Loc.GetString("photo-scene-capture-failed"), user, user);
    }

    internal bool CanStartCapture(EntityUid user) =>
        _players.TryGetSessionByEntity(user, out var session) && session.AttachedEntity == user &&
        (!_nextCapture.TryGetValue(session.UserId, out var next) || next <= _timing.RealTime);

    public bool CaptureEnabled => _cfg.GetCVar(SunriseCCVars.PhotoCaptureEnabled);

    internal bool CanUseCamera(EntityUid user)
    {
        return CanStartCapture(user) && _builder.CanFrame(user);
    }

    public bool CanCapture(EntityUid device, EntityUid user, EntityUid program)
    {
        return CaptureEnabled && CanUseCamera(user) && Exists(device) && Transform(device).ParentUid == user &&
               _photoGallery.CanUseGallery(user, program, device) && _store.Count(program) < _photoGallery.Capacity;
    }

    public bool TryCapture(EntityUid device, EntityUid user, EntityUid program, PhotoAim? aim = null)
    {
        aim ??= new PhotoAim(PhotoAim.DefaultDistance, 0);
        return CanCapture(device, user, program) && BeginAttempt(user) && aim.Value.Valid &&
               TryComp<PhotoCartridgeComponent>(program, out var camera) &&
               _players.TryGetSessionByEntity(user, out var session) &&
               Capture(user, session, aim: aim, flash: camera.FlashEnabled) is { } snapshot &&
               _store.TryStore(program, PhotoSource.Gallery, snapshot, out _);
    }

    internal bool TryDebugScene(ICommonSession session, bool replay)
    {
        if (session.AttachedEntity is not { } user || !BeginAttempt(user))
            return false;

        var previous = _store.DebugPhoto(user);
        if (replay)
        {
            if (previous is not { } saved || !_store.CanRead(user, saved))
                return false;

            RaiseNetworkEvent(new PhotoPreviewEvent(saved, true), session);
            return true;
        }

        if (!CanUseCamera(user) || Capture(user, session) is not { } scene ||
            !_store.TryStore(user, PhotoSource.Debug, scene, out var link))
            return false;

        if (previous is { } old)
            _store.Release(old);

        RaiseNetworkEvent(new PhotoPreviewEvent(link), session);
        return true;
    }

    private void StartCooldown(ICommonSession session) =>
        _nextCapture[session.UserId] = _timing.RealTime + TimeSpan.FromMilliseconds(Math.Max(1, _cfg.GetCVar(SunriseCCVars.PhotoIntervalMs)));

    internal PhotoSnapshot? CaptureAi(EntityUid brain, Angle rotation, bool flash, out EntityUid source)
    {
        source = default;
        if (!_framing.TryGetAiEye(brain, out var eye, out var grid))
            return null;

        var visible = new HashSet<Vector2i>();
        lock (_vision)
        {
            if (!_vision.TryGetPhotoView(grid, _transform.GetWorldPosition(eye), rotation, visible, out source))
                return null;
        }

        StartCooldown(Comp<ActorComponent>(brain).PlayerSession);
        _builder.TryBuildAi(eye, grid, source, visible, rotation, flash, out var snapshot);
        return snapshot;
    }

    internal PhotoSnapshot? Capture(EntityUid user, ICommonSession session, EntityUid? target = null, PhotoAim? aim = null, bool flash = false)
    {
        if (Transform(user).MapUid == null)
            return null;

        StartCooldown(session);
        var position = target is { } subject
            ? _transform.GetWorldPosition(subject)
            : _framing.GetCameraPosition(user, aim?.Distance ?? PhotoAim.DefaultDistance, cardinal: aim != null);
        var rotation = aim is { } camera ? new Angle(camera.ViewRotation) : _transform.GetWorldRotation(user);
        _builder.TryBuild(user, position, rotation, out var snapshot, flash);
        return snapshot;
    }
}
