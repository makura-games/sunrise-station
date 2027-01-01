using System.Linq;
using Content.Shared._Sunrise.CopyMachine;
using Content.Shared.GameTicking;
using Content.Shared.Mobs.Systems;
using Content.Shared.StationAi;
using Robust.Shared.Timing;
using Content.Shared.Silicons.StationAi;
using Content.Shared._Sunrise.Photography;
using Content.Shared._Sunrise.Silicons;
using Content.Server._Sunrise.Photography;
using Content.Shared.Silicons.Borgs.Components;
using Content.Shared.UserInterface;
using Robust.Shared.Player;

namespace Content.Server._Sunrise.Silicons;

public sealed partial class SiliconGallerySystem : EntitySystem
{
    [Dependency] private SharedUserInterfaceSystem _ui = default!;
    [Dependency] private PhotoStoreSystem _photoStore = default!;
    [Dependency] private PhotoCaptureSystem _photos = default!;

    [Dependency] private StationAiBorgParentSystem _parents = default!;
    [Dependency] private MobStateSystem _mob = default!;
    [Dependency] private IGameTiming _timing = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<BorgChassisComponent, BorgAiLinkChangedEvent>(OnLinkChanged);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(OnRestart);
        SubscribeLocalEvent<BorgPhotoAlbumComponent, PhotoAccessEvent>(OnAccess);
        SubscribeLocalEvent<IntrinsicUIComponent, PhotoCanAddEvent>(OnCanAdd);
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
            UpdateAlbum(ent.Owner);
    }

    private void OnLinkChanged(Entity<BorgChassisComponent> ent, ref BorgAiLinkChangedEvent args)
    {
        if (args.Parent is { } brain)
            SyncPhotos(ent.Owner, brain);

        UpdateAlbum(ent.Owner);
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

    private void OnRestart(RoundRestartCleanupEvent args)
    {
        var query = AllEntityQuery<BorgPhotoAlbumComponent>();
        while (query.MoveNext(out _, out var album))
        {
            album.Photos.Clear();
            album.DeletedCopies.Clear();
        }
    }

    private void OnCanAdd(Entity<IntrinsicUIComponent> ent, ref PhotoCanAddEvent args)
    {
        if (args.Source != PhotoSource.Silicon)
            return;

        var capacity = HasComp<BorgChassisComponent>(ent.Owner) ? SiliconGalleryState.BorgCapacity :
            HasComp<StationAiHeldComponent>(ent.Owner) ? SiliconGalleryState.AiCapacity : 0;
        args.Allowed = _photoStore.Count(ent.Owner) < capacity;
    }

    private void OnAccess(Entity<BorgPhotoAlbumComponent> ent, ref PhotoAccessEvent args)
    {
        if (args.Source == PhotoSource.Silicon && !args.Forward)
            args.Allowed = (ent.Owner == args.User || _parents.ConnectedParent(args.User) == ent.Owner) &&
                (_ui.IsUiOpen(args.User, SiliconGalleryKey.Key, args.User) ||
                 _ui.GetActorUis(args.User).Any(ui => ui.Key is CopyMachineUiKey.Key));
    }

    public bool CanPrint(EntityUid user, PhotoLink link) =>
        _photoStore.TryGetBinding(link, out var binding) && binding.Source == PhotoSource.Silicon &&
        (binding.Owner == user || _parents.ConnectedParent(user) == binding.Owner);

    public void AddPrintEntries(EntityUid user, List<PhotoEntry> entries)
    {
        entries.AddRange(_photoStore.Entries(user, PhotoSource.Silicon));
        if (_parents.ConnectedParent(user) is { } brain)
            entries.AddRange(_photoStore.Entries(brain, PhotoSource.Silicon));
    }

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

    private void UpdateAlbum(EntityUid owner, bool failed = false)
    {
        if (!_ui.IsUiOpen(owner, SiliconGalleryKey.Key, owner))
            return;

        // В состояние входят только подписи и ссылки. Изображения запрашиваются по мере прокрутки.
        var shared = _parents.ConnectedParent(owner) is { } brain ? AlbumPhotos(brain) : null;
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

    private bool CanAiSnapshot(EntityUid brain)
    {
        return HasComp<StationAiHeldComponent>(brain) && !_mob.IsDead(brain) && _photos.CanStartCapture(brain) &&
               (!TryComp<BorgPhotoAlbumComponent>(brain, out var album) || album.Photos.Count < SiliconGalleryState.AiCapacity);
    }

    private bool TryAiSnapshot(EntityUid brain, double rotation, bool flash)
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

    private bool CanSnapshot(Entity<BorgChassisComponent?> borg)
    {
        return Resolve(borg.Owner, ref borg.Comp, false) && _photos.CanUseCamera(borg.Owner) &&
               CanStorePhoto(borg);
    }

    private bool TrySnapshot(Entity<BorgChassisComponent?> borg, PhotoAim aim, bool flash)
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

    private bool CanStorePhoto(EntityUid borg) =>
        _parents.CanUseCamera(borg) && !HasComp<BorgLockdownComponent>(borg) &&
        _photoStore.Count(borg) < SiliconGalleryState.BorgCapacity;

    private void StorePhoto(EntityUid borg, PhotoLink link)
    {
        var photo = new BorgPhoto(Name(borg), link, _timing.CurTime);
        EnsureComp<BorgPhotoAlbumComponent>(borg).Photos.Add(photo);
        RefreshGallery(borg);
        if (_parents.ConnectedParent(borg) is { } brain)
            SyncPhotos(borg, brain);
    }

    private void SyncPhotos(EntityUid borg, EntityUid brain)
    {
        if (!TryComp<BorgPhotoAlbumComponent>(borg, out var source))
            return;

        var target = EnsureComp<BorgPhotoAlbumComponent>(brain);
        var added = false;
        foreach (var photo in source.Photos)
        {
            if (target.DeletedCopies.Contains(photo.Link.Id) || target.Photos.Exists(p => p.Link.Id == photo.Link.Id))
                continue;
            if (!_photoStore.TryGetBinding(photo.Link, out var binding) || binding != (borg, PhotoSource.Silicon))
                continue;

            if (target.Photos.Count >= SiliconGalleryState.AiCapacity)
            {
                target.DeletedCopies.Add(target.Photos[0].Link.Id);
                _photoStore.Release(target.Photos[0].Link);
                target.Photos.RemoveAt(0);
            }
            if (!_photoStore.TryLink(photo.Link, brain, PhotoSource.Silicon, out var copy))
                continue;

            target.Photos.Add(photo with { Link = copy });
            added = true;
        }

        if (added)
        {
            _parents.Notify(brain, "station-ai-camera-received", borg);
            RefreshGallery(brain);
        }
    }
}
