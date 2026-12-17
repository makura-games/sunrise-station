using Content.Shared.Interaction;
using Content.Shared.Popups;
using Content.Shared.Tools.Components;
using Robust.Shared.Containers;
using Content.Shared.Tools.Systems;
using Robust.Shared.Audio.Systems;
using System.Linq;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Weapons.Ranged.Systems;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Examine;
using Content.Shared.DoAfter;

namespace Content.Shared._Sunrise.FiringPins;

public sealed partial class FiringPinSystem : EntitySystem
{
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedToolSystem _tool = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<FiringPinHolderComponent, ComponentStartup>(OnStartup);
        SubscribeLocalEvent<FiringPinHolderComponent, InteractUsingEvent>(OnInteractUsing);
        SubscribeLocalEvent<FiringPinHolderComponent, EntRemovedFromContainerMessage>(OnPinRemoved);
        SubscribeLocalEvent<FiringPinHolderComponent, ExaminedEvent>(OnExamined);

        SubscribeLocalEvent<FiringPinHolderComponent, FiringPinRemovalFinishEvent>(OnPinRemovalFinish);
        SubscribeLocalEvent<FiringPinHolderComponent, AttemptShootEvent>(OnBeforeGunShot);
        SubscribeLocalEvent<FiringPinHolderComponent, GunShotEvent>(OnGunShot); // Sunrise added - передаём выстрел установленному ударнику
    }

    public bool CanFire(Entity<FiringPinHolderComponent> ent) => ent.Comp.PinContainer.ContainedEntities.Count > 0;

    public EntityUid[] FiringPins(Entity<FiringPinHolderComponent> ent) => ent.Comp.PinContainer.ContainedEntities.ToArray();

    private void OnStartup(Entity<FiringPinHolderComponent> ent, ref ComponentStartup args)
    {
        ent.Comp.PinContainer = _container.EnsureContainer<Container>(ent.Owner, FiringPinHolderComponent.PinContainerName);
    }

    private void OnInteractUsing(Entity<FiringPinHolderComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled) return;

        if (HasComp<FiringPinComponent>(args.Used))
        {
            args.Handled = true;
            TryInsertPin(ent, args.Used, args.User);
        }
        else if (TryComp<ToolComponent>(args.Used, out _) &&
                   _tool.HasQuality(args.Used, ent.Comp.PinExtractionMethod))
        {
            args.Handled = true;
            TryRemovePin(ent, args.Used, args.User);
        }
    }

    public bool CanInsertPin(Entity<FiringPinHolderComponent> ent, EntityUid pin, EntityUid user, bool quiet = false)
    {
        if (!TryComp<FiringPinComponent>(pin, out var pinComp))
            return false;

        string? failure = ent.Comp.PinLocked ? "firing-pin-locked"
            : ent.Comp.PinContainer.ContainedEntities.Count > 0 ? "firing-pin-already-there"
            : !pinComp.Universal && !ent.Comp.SupportedPins.Contains(pinComp.PinType) ? "firing-pin-no-fit"
            : null;
        if (failure == null)
            return true;

        if (!quiet)
            _popup.PopupClient(Loc.GetString(failure), ent.Owner, user);
        return false;
    }

    public bool TryInsertPin(Entity<FiringPinHolderComponent> ent, EntityUid pin, EntityUid user)
    {
        if (!CanInsertPin(ent, pin, user))
            return false;

        return InsertPin(ent, pin, user);
    }

    private bool InsertPin(Entity<FiringPinHolderComponent> ent, EntityUid pin, EntityUid user)
    {
        if (!_container.Insert(pin, ent.Comp.PinContainer))
            return false;

        _popup.PopupClient(Loc.GetString("firing-pin-inserted"), ent.Owner, user);
        _audio.PlayPredicted(ent.Comp.PinInsertionSound, ent.Owner, user);
        return true;
    }

    public bool CanRemovePin(Entity<FiringPinHolderComponent> ent, EntityUid tool, EntityUid user, bool quiet = false)
    {
        if (!HasComp<ToolComponent>(tool) || !_tool.HasQuality(tool, ent.Comp.PinExtractionMethod))
            return false;

        string? failure = ent.Comp.PinLocked ? "firing-pin-locked"
            : ent.Comp.PinContainer.ContainedEntities.Count == 0 ? "firing-pin-holder-empty"
            : null;
        if (failure == null)
            return true;

        if (!quiet)
            _popup.PopupClient(Loc.GetString(failure), ent.Owner, user);
        return false;
    }

    public bool TryRemovePin(Entity<FiringPinHolderComponent> ent, EntityUid tool, EntityUid user)
    {
        if (!CanRemovePin(ent, tool, user))
            return false;

        return StartPinRemoval(ent, tool, user);
    }

    private bool StartPinRemoval(Entity<FiringPinHolderComponent> ent, EntityUid tool, EntityUid user)
    {
        var pin = ent.Comp.PinContainer.ContainedEntities[0];
        var ev = new FiringPinRemovalFinishEvent(GetNetEntity(pin), ent.Comp.PinRevision);
        var started = _tool.UseTool(tool, user, ent.Owner, TimeSpan.FromSeconds(ent.Comp.PinExtractionDelay),
            new[] { ent.Comp.PinExtractionMethod }, ev, out var id);
        if (id != null)
            ent.Comp.ActivePinRemovals.Add(id.Value);
        return started;
    }

    public void OnPinInserted(Entity<FiringPinHolderComponent> ent, ref EntInsertedIntoContainerMessage args)
    {
        if (args.Container.ID == FiringPinHolderComponent.PinContainerName)
            AdvancePinRevision(ent);
    }

    private void OnPinRemoved(Entity<FiringPinHolderComponent> ent, ref EntRemovedFromContainerMessage args)
    {
        if (args.Container.ID == FiringPinHolderComponent.PinContainerName)
            AdvancePinRevision(ent);
    }

    private void AdvancePinRevision(Entity<FiringPinHolderComponent> ent)
    {
        ent.Comp.PinRevision++;
        Dirty(ent);
        foreach (var id in ent.Comp.ActivePinRemovals.ToArray())
        {
            if (_doAfter.IsRunning(id))
                _doAfter.Cancel(id);
        }
        ent.Comp.ActivePinRemovals.Clear();
    }

    private void OnExamined(Entity<FiringPinHolderComponent> ent, ref ExaminedEvent args)
    {
        var pins = FiringPins(ent);
        if (pins.Count() == 0)
        {
            args.PushMarkup(Loc.GetString("firing-pin-no-pin"));
            return;
        }

        foreach (var pin in pins)
        {
            // Передаём осмотр ударнику, чтобы он мог показать счётчик выстрелов.
            RaiseLocalEvent(pin, args);
        }
    }

    private void OnPinRemovalFinish(Entity<FiringPinHolderComponent> ent, ref FiringPinRemovalFinishEvent args)
    {
        ent.Comp.ActivePinRemovals.Remove(args.DoAfter.Id);
        if (!args.Cancelled)
            TryFinishPinRemoval(ent, args.Pin, args.Revision, args.User);
    }

    public bool CanFinishPinRemoval(Entity<FiringPinHolderComponent> ent, NetEntity pin, uint revision)
    {
        return !ent.Comp.PinLocked && revision == ent.Comp.PinRevision &&
               ent.Comp.PinContainer.ContainedEntities.Count == 1 &&
               GetNetEntity(ent.Comp.PinContainer.ContainedEntities[0]) == pin;
    }

    public bool TryFinishPinRemoval(Entity<FiringPinHolderComponent> ent, NetEntity pin, uint revision, EntityUid user)
    {
        if (!CanFinishPinRemoval(ent, pin, revision))
            return false;

        FinishPinRemoval(ent, user);
        return true;
    }

    private void FinishPinRemoval(Entity<FiringPinHolderComponent> ent, EntityUid user)
    {
        var firingPins = FiringPins(ent);
        _container.EmptyContainer(ent.Comp.PinContainer, reparent: false);
        // Передаём извлечённые ударники в руки или кладём рядом.
        foreach (var pin in firingPins)
        {
            _hands.PickupOrDrop(user, pin, dropNear: true);
        }
        _popup.PopupClient(Loc.GetString("firing-pin-removed"), ent.Owner, user);
        _audio.PlayPredicted(ent.Comp.PinExtractionSound, ent.Owner, user);
    }

    private void OnBeforeGunShot(Entity<FiringPinHolderComponent> ent, ref AttemptShootEvent args)
    {
        if(CanFire(ent))
        {
            var prefireEvent = new FiringPinFireAttemptEvent(args.User, ent.Owner);
            var firingPins = FiringPins(ent);
            foreach(var pin in firingPins)
            {
                RaiseLocalEvent(pin, ref prefireEvent);
            }

            if(!prefireEvent.Cancelled) return;
        }

        // Сообщаем об отказе выстрела.
        args.Cancelled = true;
        _popup.PopupClient(Loc.GetString("firing-pin-weapon-failure"), ent.Owner, args.User);

        if(!TryComp<GunComponent>(ent.Owner, out var gun)) return;
        _audio.PlayPredicted(gun.SoundEmpty, ent.Owner, args.User);
    }

    private void OnGunShot(Entity<FiringPinHolderComponent> ent, ref GunShotEvent args)
    {
        foreach (var pin in ent.Comp.PinContainer.ContainedEntities)
            RaiseLocalEvent(pin, ref args);
    }
}
