using Content.Shared._Sunrise.CopyMachine;
using System.Linq;
using Content.Shared._Sunrise.CartridgeLoader.Cartridges;
using Content.Shared._Sunrise.Photography;
using Content.Shared._Sunrise.SunriseCCVars;
using Content.Shared.CartridgeLoader;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Inventory;
using Content.Shared.PDA;
using Content.Shared.MassMedia.Components;
using Content.Server._Sunrise.CartridgeLoader.Cartridges;
using Robust.Server.GameObjects;
using Robust.Shared.Configuration;

namespace Content.Server._Sunrise.Photography;

public sealed partial class PhotoGallerySystem : EntitySystem
{
    [Dependency] private PhotoStoreSystem _store = default!;
    [Dependency] private CartridgeLoaderSystem _loaders = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private UserInterfaceSystem _ui = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private InventorySystem _inventory = default!;

    public int Capacity => Math.Clamp(_cfg.GetCVar(SunriseCCVars.PhotoGallerySize), 0, 256);

    public List<PhotoEntry> Gallery(EntityUid program) => _store.Entries(program, PhotoSource.Gallery);

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<PhotoCartridgeComponent, PhotoCanAddEvent>(OnCanAdd);
        SubscribeLocalEvent<PhotoCartridgeComponent, PhotoAccessEvent>(OnPhotoAccess);
    }

    private void OnCanAdd(Entity<PhotoCartridgeComponent> ent, ref PhotoCanAddEvent args)
    {
        if (args.Source == PhotoSource.Gallery)
            args.Allowed = _store.Count(ent) < Capacity;
    }

    private void OnPhotoAccess(Entity<PhotoCartridgeComponent> ent, ref PhotoAccessEvent args)
    {
        if (args.Source != PhotoSource.Gallery)
            return;

        if (args.Forward)
        {
            args.Allowed = CanAttach(args.User, args.Link);
            return;
        }

        args.Allowed = TryComp<CartridgeComponent>(ent, out var cart) && cart.LoaderUid is { } device &&
                       (CanUseGallery(args.User, ent, device) || CanPreviewAttachment(args.User, args.Link, device));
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
        => _cfg.GetCVar(SunriseCCVars.PhotoUploadEnabled) ? PdaGallery(user, device) : [];

    public List<PhotoEntry> PrinterGallery(EntityUid user) => PdaGallery(user, null);

    private List<PhotoEntry> PdaGallery(EntityUid user, EntityUid? device)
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

            var program = _loaders.TryGetProgram<PhotoCartridgeComponent>((source, loader));
            if (program is { } photo)
                entries.AddRange(Gallery(photo.Owner));
        }
    }

    public bool CanAttach(EntityUid user, PhotoLink link, EntityUid? device = null)
    {
        return _cfg.GetCVar(SunriseCCVars.PhotoUploadEnabled) && OwnsPhoto(user, link, device);
    }

    public bool CanPrint(EntityUid user, PhotoLink link) => OwnsPhoto(user, link, null);

    private bool OwnsPhoto(EntityUid user, PhotoLink link, EntityUid? device)
    {
        return _store.TryGetBinding(link, out var binding) && binding.Source == PhotoSource.Gallery &&
               TryComp<CartridgeComponent>(binding.Owner, out var cart) && cart.LoaderUid is { } loader &&
               (device == null || device == loader) && HasPda(user, loader);
    }

    private bool CanPreviewAttachment(EntityUid user, PhotoLink link, EntityUid device)
    {
        if (_ui.GetActorUis(user).Any(ui => ui.Key is CopyMachineUiKey.Key) && OwnsPhoto(user, link, device))
            return true;

        if (!CanAttach(user, link, device))
            return false;

        if (TryComp<CartridgeLoaderComponent>(device, out var loader) &&
            loader.ActiveProgram is { } active && HasComp<MessengerCartridgeComponent>(active) &&
            _ui.IsUiOpen(device, loader.UiKey, user))
            return true;

        return _ui.GetActorUis(user).Any(ui => ui.Key is NewsWriterUiKey.Key);
    }

    public bool CanUseGallery(EntityUid user, EntityUid program, EntityUid device)
    {
        return HasPda(user, device) &&
               TryComp<CartridgeLoaderComponent>(device, out var loader) && loader.ActiveProgram == program &&
               TryComp<CartridgeComponent>(program, out var cart) && cart.LoaderUid == device &&
               HasComp<PhotoCartridgeComponent>(program) && _ui.IsUiOpen(device, loader.UiKey, user);
    }
}
