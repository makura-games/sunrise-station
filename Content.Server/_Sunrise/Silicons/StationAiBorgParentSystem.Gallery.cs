using Content.Shared.Silicons.StationAi;
using Content.Shared._Sunrise.Photography;
using Content.Shared._Sunrise.Silicons;
using Content.Server._Sunrise.Photography;
using Content.Shared.Silicons.Borgs.Components;
using Content.Shared.UserInterface;
using Robust.Shared.Player;

namespace Content.Server._Sunrise.Silicons;

public sealed partial class StationAiBorgParentSystem
{
    [Dependency] private SharedUserInterfaceSystem _ui = default!;
    [Dependency] private PhotoStoreSystem _photoStore = default!;
    [Dependency] private PhotoCaptureSystem _photos = default!;

    private void InitializeGallery()
    {
        Subs.BuiEvents<IntrinsicUIComponent>(SiliconGalleryKey.Key, subs =>
        {
            subs.Event<BoundUIOpenedEvent>(OnGalleryOpened);
            subs.Event<SiliconSnapshotMessage>(OnSnapshot);
            subs.Event<SiliconDeletePhotoMessage>(OnDeletePhoto);
        });
    }

    private void OnGalleryOpened(Entity<IntrinsicUIComponent> ent, ref BoundUIOpenedEvent args)
    {
        if (args.Actor == ent.Owner)
            RefreshGallery(ent.Owner);
    }

    private void OnDeletePhoto(Entity<IntrinsicUIComponent> ent, ref SiliconDeletePhotoMessage args)
    {
        if (args.Actor != ent.Owner || !_ui.IsUiOpen(ent.Owner, SiliconGalleryKey.Key, ent.Owner) ||
            !TryComp<BorgPhotoAlbumComponent>(ent.Owner, out var album))
            return;

        var reference = args.Reference;
        var index = album.Photos.FindIndex(photo => photo.Link.Reference == reference);
        if (index < 0)
            return;

        var link = album.Photos[index].Link;
        album.Photos.RemoveAt(index);
        if (!HasComp<BorgChassisComponent>(ent.Owner))
            album.DeletedCopies.Add(link.Id);
        _photoStore.Release(link);
        RefreshGallery(ent.Owner);
    }

    public EntityUid? SharedAlbum(EntityUid user) =>
        TryComp<BorgAiParentComponent>(user, out var link) && IsLinked(user, link.Parent) ? link.Parent : null;

    private void RefreshGallery(EntityUid owner)
    {
        UpdateAlbum(owner);
        if (HasComp<BorgChassisComponent>(owner))
            return;

        var query = EntityQueryEnumerator<BorgAiParentComponent>();
        while (query.MoveNext(out var borg, out var link))
        {
            if (link.Parent == owner)
                UpdateAlbum(borg);
        }
    }

    private List<BorgPhoto> AlbumPhotos(EntityUid owner)
    {
        List<BorgPhoto> photos = TryComp<BorgPhotoAlbumComponent>(owner, out var album) ? [.. album.Photos] : [];
        photos.Reverse();
        return photos;
    }

    private void UpdateAlbum(EntityUid owner, bool failed = false, bool disconnected = false)
    {
        if (!_ui.IsUiOpen(owner, SiliconGalleryKey.Key, owner))
            return;

        // В состояние входят только подписи и ссылки. Изображения запрашиваются по мере прокрутки.
        var shared = !disconnected && SharedAlbum(owner) is { } brain ? AlbumPhotos(brain) : null;
        _ui.SetUiState(owner, SiliconGalleryKey.Key,
            new SiliconGalleryState(AlbumPhotos(owner), HasComp<BorgChassisComponent>(owner), shared, failed));
    }

    private void OnSnapshot(Entity<IntrinsicUIComponent> ent, ref SiliconSnapshotMessage args)
    {
        if (args.Actor != ent.Owner || !_ui.IsUiOpen(ent.Owner, SiliconGalleryKey.Key, ent.Owner) || !args.Aim.Valid)
            return;

        if (HasComp<BorgChassisComponent>(ent.Owner))
            TrySnapshot((ent.Owner, null), args.Aim, args.Flash);
        else if (HasComp<StationAiHeldComponent>(ent.Owner))
            TryAiSnapshot(ent.Owner, args.Aim.ViewRotation, args.Flash);
    }

    public bool CanAiSnapshot(EntityUid brain, bool quiet = false)
    {
        return HasComp<StationAiHeldComponent>(brain) && !_mob.IsDead(brain) && _photos.CanStartCapture(brain) &&
               (!TryComp<BorgPhotoAlbumComponent>(brain, out var album) || album.Photos.Count < SiliconGalleryState.AiCapacity);
    }

    public bool TryAiSnapshot(EntityUid brain, double rotation, bool flash)
    {
        if (!CanAiSnapshot(brain) || !double.IsFinite(rotation) || !_photos.BeginAttempt(brain))
        {
            if (Exists(brain) && !_photos.IsCoolingDown(brain))
                UpdateAlbum(brain, failed: true);
            return false;
        }

        if (_photos.CaptureAi(brain, new Angle(rotation), flash, out var source) is not { } scene ||
            !_photoStore.TryStore(brain, PhotoSource.Silicon, scene, out var link))
        {
            UpdateAlbum(brain, failed: true);
            return false;
        }

        _photos.PlayShutter(source, flash);
        EnsureComp<BorgPhotoAlbumComponent>(brain).Photos.Add(new BorgPhoto(Name(brain), link, _timing.CurTime));
        RefreshGallery(brain);
        return true;
    }

    public bool CanSnapshot(Entity<BorgChassisComponent?> borg, bool quiet = false)
    {
        return Resolve(borg.Owner, ref borg.Comp, false) && _photos.CanUseCamera(borg.Owner) &&
               CanStorePhoto(borg);
    }

    public bool TrySnapshot(Entity<BorgChassisComponent?> borg, PhotoAim aim, bool flash)
    {
        if (!CanSnapshot(borg) || !aim.Valid || !_photos.BeginAttempt(borg.Owner))
        {
            if (Exists(borg) && !_photos.IsCoolingDown(borg.Owner))
                UpdateAlbum(borg.Owner, failed: true);
            return false;
        }

        var session = Comp<ActorComponent>(borg).PlayerSession;
        if (_photos.Capture(borg.Owner, session, aim: aim, flash: flash) is not { } snapshot ||
            !_photoStore.TryStore(borg.Owner, PhotoSource.Silicon, snapshot, out var link))
        {
            UpdateAlbum(borg.Owner, failed: true);
            return false;
        }

        _photos.PlayShutter(borg.Owner, flash);
        StorePhoto(borg.Owner, link);
        return true;
    }
}
