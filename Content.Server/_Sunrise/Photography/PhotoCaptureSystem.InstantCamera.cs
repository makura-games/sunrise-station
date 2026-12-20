using Content.Shared._Sunrise.Photography;
using Content.Shared.Examine;
using Content.Shared.Interaction;
using Content.Shared.Popups;
using Robust.Server.GameObjects;

namespace Content.Server._Sunrise.Photography;

public sealed partial class PhotoCaptureSystem
{
    [Dependency] private UserInterfaceSystem _ui = default!;
    [Dependency] private SharedPopupSystem _popup = default!;

    private void InitializeInstantCamera()
    {
        SubscribeLocalEvent<SunriseInstantCameraComponent, BoundUIOpenedEvent>(OnCameraOpened);
        SubscribeLocalEvent<SunriseInstantCameraComponent, SunriseTakePhotoMessage>(OnTakePhoto);
        SubscribeLocalEvent<SunriseInstantCameraComponent, InteractUsingEvent>(OnLoadFilm);
        SubscribeLocalEvent<SunriseInstantCameraComponent, ExaminedEvent>(OnExamineCamera);
    }

    private void OnCameraOpened(Entity<SunriseInstantCameraComponent> ent, ref BoundUIOpenedEvent args)
        => UpdateCamera(ent);

    private void UpdateCamera(Entity<SunriseInstantCameraComponent> ent)
        => _ui.SetUiState(ent.Owner, SunriseInstantCameraUiKey.Key,
            new SunriseInstantCameraState(ent.Comp.Remaining, ent.Comp.ReadyAt));

    private void OnExamineCamera(Entity<SunriseInstantCameraComponent> ent, ref ExaminedEvent args)
    {
        if (args.IsInDetailsRange)
            args.PushText(Loc.GetString("sunrise-camera-remaining", ("count", ent.Comp.Remaining)));
    }

    private void OnTakePhoto(Entity<SunriseInstantCameraComponent> ent, ref SunriseTakePhotoMessage args)
        => TryTakePhoto((ent.Owner, ent.Comp), args.Actor, args.Aim, args.Flash);

    public bool CanTakePhoto(Entity<SunriseInstantCameraComponent?> ent, EntityUid user, PhotoAim aim, bool quiet = false)
    {
        return Resolve(ent.Owner, ref ent.Comp, false) && aim.Valid && ent.Comp.Remaining > 0 &&
               ent.Comp.ReadyAt <= _timing.CurTime && _hands.IsHolding(user, ent.Owner, out _) &&
               _ui.IsUiOpen(ent.Owner, SunriseInstantCameraUiKey.Key, user) && CanUseCamera(user);
    }

    public void NotifyFailure(EntityUid user)
    {
        _popup.PopupEntity(Loc.GetString("photo-scene-capture-failed"), user, user);
    }

    public bool TryTakePhoto(Entity<SunriseInstantCameraComponent?> ent, EntityUid user, PhotoAim aim, bool flash)
    {
        if (!CanTakePhoto(ent, user, aim))
        {
            if (!IsCoolingDown(user) && CompOrNull<SunriseInstantCameraComponent>(ent.Owner)?.ReadyAt <= _timing.CurTime)
                NotifyFailure(user);
            return false;
        }

        if (!Resolve(ent.Owner, ref ent.Comp) || !BeginAttempt(user) ||
            !_players.TryGetSessionByEntity(user, out var session) ||
            Capture(user, session, aim: aim, flash: flash) is not { } snapshot)
        {
            NotifyFailure(user);
            return false;
        }

        var print = Spawn("SunrisePhotograph", Transform(user).Coordinates);
        if (!_store.TryStore(print, PhotoSource.Print, snapshot, out _))
        {
            QueueDel(print);
            NotifyFailure(user);
            return false;
        }

        ent.Comp.Remaining--;
        ent.Comp.ReadyAt = _timing.CurTime + TimeSpan.FromSeconds(6.4);
        Dirty(ent.Owner, ent.Comp); // Sunrise added - синхронизация числа кадров для статусной панели в руке
        PlayShutter(ent.Owner, flash);
        _hands.PickupOrDrop(user, print, dropNear: true);
        UpdateCamera((ent.Owner, ent.Comp));
        return true;
    }

    private void OnLoadFilm(Entity<SunriseInstantCameraComponent> ent, ref InteractUsingEvent args)
    {
        if (!args.Handled)
            args.Handled = TryLoadFilm((ent.Owner, ent.Comp), args.User, args.Used);
    }

    public bool CanLoadFilm(Entity<SunriseInstantCameraComponent?> ent, EntityUid user, EntityUid film, bool quiet = false)
    {
        if (!Resolve(ent.Owner, ref ent.Comp, false) || !HasComp<SunriseCameraFilmComponent>(film) ||
            !_hands.IsHolding(user, film, out _))
            return false;

        if (ent.Comp.Remaining == 0)
            return true;

        if (!quiet)
            _popup.PopupEntity(Loc.GetString("sunrise-camera-not-empty"), ent.Owner, user);
        return false;
    }

    public bool TryLoadFilm(Entity<SunriseInstantCameraComponent?> ent, EntityUid user, EntityUid film)
    {
        if (!CanLoadFilm(ent, user, film) || !Resolve(ent.Owner, ref ent.Comp) || !_hands.TryDrop(user, film))
            return false;

        QueueDel(film);
        ent.Comp.Remaining = SunriseInstantCameraComponent.Capacity;
        Dirty(ent.Owner, ent.Comp); // Sunrise added - синхронизация числа кадров для статусной панели в руке
        UpdateCamera((ent.Owner, ent.Comp));
        _popup.PopupEntity(Loc.GetString("sunrise-camera-loaded"), ent.Owner, user);
        return true;
    }
}
