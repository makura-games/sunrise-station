using Content.Shared._Sunrise.CopyMachine;
using System.IO;
using System.Linq;
using Content.Server._Sunrise.Silicons;
using Content.Shared._Sunrise.CartridgeLoader.Cartridges;
using Content.Shared._Sunrise.Photography;
using Content.Shared._Sunrise.Silicons;
using Content.Shared._Sunrise.SunriseCCVars;
using Content.Shared.CartridgeLoader;
using Content.Shared.GameTicking;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Inventory;
using Content.Shared.PDA;
using Content.Shared.MassMedia.Components;
using Content.Shared.Verbs;
using Content.Shared.Paper;
using Content.Server._Sunrise.CartridgeLoader.Cartridges;
using Robust.Server.GameObjects;
using Robust.Shared.Configuration;
using Robust.Shared.Serialization;
using Robust.Shared.Timing;

namespace Content.Server._Sunrise.Photography;

public enum PhotoSource : byte
{
    Gallery,
    Silicon,
    Print,
    Message,
    Article,
    Debug,
    PrintQueue,
    Paper,
}

[RegisterComponent]
public sealed partial class PhotoLinksComponent : Component
{
    public readonly HashSet<PhotoLink> Links = new();
}

/// <summary>
/// Владелец сообщения или статьи подтверждает доступ к конкретному вложению.
/// Без подтверждения ссылка закрыта, в том числе для черновиков.
/// </summary>
[ByRefEvent]
public record struct PhotoAccessEvent(EntityUid User, PhotoLink Link, PhotoSource Source, bool Forward)
{
    public bool Allowed;
}

public sealed partial class PhotoStoreSystem : EntitySystem
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IRobustSerializer _serializer = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private UserInterfaceSystem _ui = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private InventorySystem _inventory = default!;

    private sealed class Frame(PhotoSnapshot scene, int bytes, TimeSpan timestamp)
    {
        public readonly PhotoSnapshot Scene = scene;
        public readonly int Bytes = bytes;
        public readonly TimeSpan Timestamp = timestamp;
        public int References;
    }

    // Буфер используется только синхронно на игровом потоке. Превышение лимита
    // прерывает сериализацию до регистрации ссылки и изменения счётчиков.
    private readonly byte[] _buffer = new byte[PhotoSnapshot.MaxBytes];
    private readonly Dictionary<Guid, Frame> _frames = new();
    private readonly Dictionary<PhotoLink, (EntityUid Owner, PhotoSource Source)> _links = new();
    public long StoredBytes { get; private set; }
    public int GallerySize => Math.Clamp(_cfg.GetCVar(SunriseCCVars.PhotoGallerySize), 0, 256);

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<PhotoLinksComponent, GetVerbsEvent<AlternativeVerb>>(OnGetVerbs);
        SubscribeLocalEvent<PhotoLinksComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(OnRestart);
    }

    private void OnGetVerbs(Entity<PhotoLinksComponent> ent, ref GetVerbsEvent<AlternativeVerb> args)
    {
        if (!args.CanAccess || !args.CanInteract || !HasComp<SunrisePhotographComponent>(ent) ||
            ent.Comp.Links.Count == 0)
            return;

        var user = args.User;
        args.Verbs.Add(new AlternativeVerb
        {
            Text = Loc.GetString("photo-snapshot-view"),
            Act = () => _ui.OpenUi(ent.Owner, PaperComponent.PaperUiKey.Key, user),
        });
    }

    private void OnRestart(RoundRestartCleanupEvent args)
    {
        var query = AllEntityQuery<PhotoLinksComponent>();
        while (query.MoveNext(out var uid, out var links))
        {
            links.Links.Clear();
            if (TryComp<BorgPhotoAlbumComponent>(uid, out var album))
            {
                album.Photos.Clear();
                album.DeletedCopies.Clear();
            }
        }
        _links.Clear();
        _frames.Clear();
        StoredBytes = 0;
    }

    private void OnShutdown(Entity<PhotoLinksComponent> ent, ref ComponentShutdown args)
    {
        foreach (var link in ent.Comp.Links.ToArray())
            Release(link);
    }

    public bool TryStore(EntityUid owner, PhotoSource source, PhotoSnapshot scene, out PhotoLink link)
    {
        link = default;
        if (!CanAdd(owner, source) || _frames.Count >= 65536)
            return false;

        var limit = Math.Clamp(_cfg.GetCVar(SunriseCCVars.PhotoFrameBytes), 0, _buffer.Length);
        var candidate = new PhotoLink(Guid.NewGuid(), Guid.NewGuid());
        int bytes;
        try
        {
            using var stream = new MemoryStream(_buffer, 0, limit, true);
            stream.SetLength(0);
            _serializer.Serialize(stream, new PhotoReplyEvent(candidate, true, scene));
            bytes = checked((int) stream.Length);
            // Состояния компонентов могут содержать изменяемые коллекции сущностей раунда.
            stream.Position = 0;
            var frozen = _serializer.Deserialize<PhotoReplyEvent>(stream);
            scene = frozen.Snapshot!;
        }
        catch (NotSupportedException)
        {
            // MemoryStream с фиксированным буфером нельзя расширить.
            return false;
        }
        catch (Exception e)
        {
            Log.Error($"Photo serialization failed: {e}");
            return false;
        }

        if (StoredBytes + bytes > _cfg.GetCVar(SunriseCCVars.PhotoRoundBytes))
            return false;

        var frame = new Frame(scene, bytes, _timing.CurTime);
        Register(owner, source, candidate, frame);
        _frames.Add(candidate.Id, frame);
        StoredBytes += bytes;
        link = candidate;
        return true;
    }

    private bool CanAdd(EntityUid owner, PhotoSource source)
    {
        if (TerminatingOrDeleted(owner) || _links.Count >= 131072)
            return false;

        return source switch
        {
            PhotoSource.PrintQueue => HasComp<CopyMachineComponent>(owner),
            PhotoSource.Paper => HasComp<PaperComponent>(owner) && Count(owner) == 0,
            PhotoSource.Debug => true,
            PhotoSource.Gallery => HasComp<PhotoCartridgeComponent>(owner) && Count(owner) < GallerySize,
            PhotoSource.Print => HasComp<SunrisePhotographComponent>(owner) && Count(owner) == 0,
            PhotoSource.Silicon => Count(owner) < SiliconGalleryState.AiCapacity,
            PhotoSource.Article => HasComp<StationNewsComponent>(owner),
            PhotoSource.Message => HasComp<Content.Server._Sunrise.Messenger.MessengerServerComponent>(owner),
            _ => false,
        };
    }

    private void Register(EntityUid owner, PhotoSource source, PhotoLink link, Frame frame)
    {
        EnsureComp<PhotoLinksComponent>(owner).Links.Add(link);
        _links.Add(link, (owner, source));
        frame.References++;
        if (source == PhotoSource.Print && _ui.HasUi(owner, PaperComponent.PaperUiKey.Key))
        {
            var state = new PaperComponent.PaperBoundUserInterfaceState(string.Empty, Color.Black, [], photo: link);
            _ui.SetUiState(owner, PaperComponent.PaperUiKey.Key, state);
        }
    }

    internal bool IsSiliconPhoto(EntityUid owner, PhotoLink link) =>
        _links.TryGetValue(link, out var binding) && binding == (owner, PhotoSource.Silicon) &&
        _frames.ContainsKey(link.Id);

    /// <summary>
    /// Копирование внутри сервера, например при синхронизации борга с ИИ.
    /// Пользовательская пересылка требует отдельной проверки CanForward.
    /// </summary>
    internal bool TryLink(PhotoLink original, EntityUid owner, PhotoSource source, out PhotoLink link)
    {
        link = default;
        if (!_links.ContainsKey(original) || !_frames.TryGetValue(original.Id, out var frame) || !CanAdd(owner, source))
            return false;

        link = new PhotoLink(original.Id, Guid.NewGuid());
        Register(owner, source, link, frame);
        return true;
    }

    public void Release(PhotoLink link)
    {
        if (!_links.Remove(link, out var binding))
            return;

        if (TryComp<PhotoLinksComponent>(binding.Owner, out var links))
            links.Links.Remove(link);

        if (binding.Source == PhotoSource.Print && !TerminatingOrDeleted(binding.Owner) &&
            _ui.HasUi(binding.Owner, PaperComponent.PaperUiKey.Key))
            _ui.SetUiState(binding.Owner, PaperComponent.PaperUiKey.Key, null);

        var frame = _frames[link.Id];
        if (--frame.References != 0)
            return;

        _frames.Remove(link.Id);
        StoredBytes -= frame.Bytes;
    }

    internal PhotoLink? DebugPhoto(EntityUid user)
    {
        if (TryComp<PhotoLinksComponent>(user, out var links))
        {
            foreach (var link in links.Links)
            {
                if (_links[link].Source == PhotoSource.Debug)
                    return link;
            }
        }

        return null;
    }

    public int Count(EntityUid owner) => TryComp<PhotoLinksComponent>(owner, out var links) ? links.Links.Count : 0;

    public List<PhotoEntry> Gallery(EntityUid program)
    {
        var entries = new List<PhotoEntry>();
        if (!TryComp<PhotoLinksComponent>(program, out var links))
            return entries;

        foreach (var link in links.Links)
        {
            if (_links[link].Source == PhotoSource.Gallery)
                entries.Add(new PhotoEntry(link, _frames[link.Id].Timestamp));
        }

        entries.Sort(static (a, b) => b.Timestamp.CompareTo(a.Timestamp));
        return entries;
    }

    private static readonly string[] PdaSlots = ["id", "belt"];

    public IEnumerable<EntityUid> EnumeratePdas(EntityUid user)
    {
        foreach (var held in _hands.EnumerateHeld(user))
        {
            if (IsPda(held))
                yield return held;
        }

        foreach (var slot in PdaSlots)
        {
            if (_inventory.TryGetSlotEntity(user, slot, out var item) && IsPda(item.Value))
                yield return item.Value;
        }

        bool IsPda(EntityUid device) => HasComp<PdaComponent>(device) && Transform(device).ParentUid == user;
    }

    private bool HasPda(EntityUid user, EntityUid device) => EnumeratePdas(user).Contains(device);

    public List<PhotoEntry> AttachmentGallery(EntityUid user, EntityUid? device = null)
    {
        var entries = new List<PhotoEntry>();
        if (device is { } pda)
            Add(pda);
        else
        {
            foreach (var owned in EnumeratePdas(user))
                Add(owned);
        }

        return entries;

        void Add(EntityUid source)
        {
            if (!HasPda(user, source) || !TryComp<CartridgeLoaderComponent>(source, out var loader))
                return;

            var program = EntityManager.System<CartridgeLoaderSystem>().TryGetProgram<PhotoCartridgeComponent>((source, loader));
            if (program is { } photo)
                entries.AddRange(Gallery(photo.Owner));
        }
    }

    public bool TryPublish(EntityUid user, EntityUid station, List<PhotoLink> originals, out List<PhotoLink> published)
    {
        published = new List<PhotoLink>();
        if (originals.Count > 10 || originals.Distinct().Count() != originals.Count)
            return false;

        foreach (var original in originals)
        {
            if (CanAttach(user, original) && TryForward(user, original, station, PhotoSource.Article, out var copy))
            {
                published.Add(copy);
                continue;
            }

            foreach (var link in published)
                Release(link);
            published.Clear();
            return false;
        }

        return true;
    }

    public bool CanAttach(EntityUid user, PhotoLink link, EntityUid? device = null)
    {
        return _links.TryGetValue(link, out var binding) && binding.Source == PhotoSource.Gallery &&
               TryComp<CartridgeComponent>(binding.Owner, out var cart) && cart.LoaderUid is { } loader &&
               (device == null || device == loader) && HasPda(user, loader);
    }

    private bool CanPreviewAttachment(EntityUid user, PhotoLink link, EntityUid device)
    {
        if (!CanAttach(user, link, device))
            return false;

        if (TryComp<CartridgeLoaderComponent>(device, out var loader) &&
            loader.ActiveProgram is { } active && HasComp<MessengerCartridgeComponent>(active) &&
            _ui.IsUiOpen(device, loader.UiKey, user))
            return true;

        return _ui.GetActorUis(user).Any(ui => ui.Key is NewsWriterUiKey.Key or CopyMachineUiKey.Key);
    }

    internal List<PhotoEntry> PrinterGallery(EntityUid user)
    {
        var entries = AttachmentGallery(user);
        AddAlbum(user);
        if (EntityManager.System<StationAiBorgParentSystem>().SharedAlbum(user) is { } brain)
            AddAlbum(brain);

        return entries.DistinctBy(entry => entry.Link.Id).ToList();

        void AddAlbum(EntityUid owner)
        {
            if (!TryComp<BorgPhotoAlbumComponent>(owner, out var album))
                return;
            foreach (var photo in album.Photos)
                entries.Add(new PhotoEntry(photo.Link, photo.Timestamp));
        }
    }

    internal bool CanPrint(EntityUid user, PhotoLink link) =>
        CanAttach(user, link) || _links.TryGetValue(link, out var binding) &&
        binding.Source == PhotoSource.Silicon && CanAccessAlbum(user, binding.Owner, link);

    private bool CanAccessAlbum(EntityUid user, EntityUid owner, PhotoLink link) =>
        (owner == user || EntityManager.System<StationAiBorgParentSystem>().SharedAlbum(user) == owner) &&
        TryComp<BorgPhotoAlbumComponent>(owner, out var album) && album.Photos.Any(p => p.Link == link);

    public bool CanUseGallery(EntityUid user, EntityUid program, EntityUid device)
    {
        return HasPda(user, device) &&
               TryComp<CartridgeLoaderComponent>(device, out var loader) && loader.ActiveProgram == program &&
               TryComp<CartridgeComponent>(program, out var cart) && cart.LoaderUid == device &&
               HasComp<PhotoCartridgeComponent>(program) && _ui.IsUiOpen(device, loader.UiKey, user);
    }

    public bool TryForward(EntityUid user, PhotoLink original, EntityUid owner, PhotoSource destination, out PhotoLink link)
    {
        link = default;
        return destination is PhotoSource.Message or PhotoSource.Article &&
               CanForward(user, original) && TryLink(original, owner, destination, out link);
    }

    public bool CanForward(EntityUid user, PhotoLink link)
    {
        return CheckAccess(user, link, true);
    }

    public bool CanRead(EntityUid user, PhotoLink link) => CheckAccess(user, link, false);

    private bool CheckAccess(EntityUid user, PhotoLink link, bool forward)
    {
        if (!_links.TryGetValue(link, out var binding) || TerminatingOrDeleted(binding.Owner) || TerminatingOrDeleted(user))
            return false;

        var owner = binding.Owner;
        switch (binding.Source)
        {
            case PhotoSource.Debug:
                return !forward && owner == user;
            case PhotoSource.Gallery:
                if (forward)
                    return CanAttach(user, link);
                return TryComp<CartridgeComponent>(owner, out var cart) && cart.LoaderUid is { } device &&
                       (CanUseGallery(user, owner, device) || CanPreviewAttachment(user, link, device));
            case PhotoSource.Print:
                return HasComp<SunrisePhotographComponent>(owner) &&
                       (_hands.IsHolding(user, owner, out _) ||
                        (!forward && _ui.IsUiOpen(owner, PaperComponent.PaperUiKey.Key, user)));
            case PhotoSource.Paper:
                return !forward && _ui.IsUiOpen(owner, PaperComponent.PaperUiKey.Key, user);
            case PhotoSource.Silicon:
                return !forward && CanAccessAlbum(user, owner, link) &&
                       (_ui.IsUiOpen(user, SiliconGalleryKey.Key, user) ||
                        _ui.GetActorUis(user).Any(ui => ui.Key is CopyMachineUiKey.Key));
            case PhotoSource.Article:
                return TryComp<StationNewsComponent>(owner, out var news) &&
                       news.Articles.Any(article => article.Photos?.Contains(link) == true);
            case PhotoSource.Message:
                var ev = new PhotoAccessEvent(user, link, binding.Source, forward);
                RaiseLocalEvent(owner, ref ev);
                return ev.Allowed;
            default:
                return false;
        }
    }

    internal (PhotoSnapshot Scene, int Bytes)? Read(EntityUid user, PhotoLink link)
    {
        if (!CanRead(user, link) || !_frames.TryGetValue(link.Id, out var frame))
            return null;

        return (frame.Scene, frame.Bytes);
    }
}
