using Content.Server.Administration;
using Content.Server.Chat.Managers;
using Content.Shared._Sunrise.Antags.Abductor;
using Content.Shared.ActionBlocker;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Inventory;
using Content.Shared.Movement.Systems;
using Content.Shared.Physics;
using Content.Shared.Popups;
using Robust.Shared.Player;

namespace Content.Server._Sunrise.Antags.Abductor;

/// <summary>
/// Позволяет отправлять скрытые послания прооперированным жертвам абдукторов.
/// </summary>
[RegisterComponent]
public sealed partial class AbductorMessageDeviceComponent : Component;

/// <summary>
/// Проверяет цель и владение коммуникатором при открытии диалога и отправке послания.
/// </summary>
public sealed partial class AbductorMessageDeviceSystem : EntitySystem
{
    [Dependency] private ActionBlockerSystem _blocker = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private SharedMoverController _mover = default!;
    [Dependency] private AbductorSystem _abductor = default!;
    [Dependency] private QuickDialogSystem _dialog = default!;
    [Dependency] private IChatManager _chat = default!;
    [Dependency] private SharedPopupSystem _popup = default!;

    private const float SightRange = 14f;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<AbductorMessageDeviceComponent, AfterInteractEvent>(OnInteract);
        SubscribeLocalEvent<AbductorSendMessageActionEvent>(OnEyeMessage);
    }

    private void OnInteract(Entity<AbductorMessageDeviceComponent> ent, ref AfterInteractEvent args)
    {
        if (args.Handled || args.Target is not { } target)
            return;

        if (TryOpenMessage(ent, args.User, target, false))
            args.Handled = true;
        else if (HasComp<AbductorComponent>(args.User))
            _popup.PopupEntity(Loc.GetString("abductor-message-invalid-target"), args.User, args.User);
    }

    private void OnEyeMessage(AbductorSendMessageActionEvent args)
    {
        if (args.Handled)
            return;

        if (!TryFindPocketDevice(args.Performer, out var device))
        {
            _popup.PopupEntity(Loc.GetString("abductor-message-no-device"), args.Performer, args.Performer);
            return;
        }

        if (TryOpenMessage(device, args.Performer, args.Target, true))
            args.Handled = true;
        else
            _popup.PopupEntity(Loc.GetString("abductor-message-invalid-target"), args.Performer, args.Performer);
    }

    private bool TryFindPocketDevice(EntityUid user, out EntityUid device)
    {
        foreach (var slot in new[] { "pocket1", "pocket2" })
        {
            if (_inventory.TryGetSlotEntity(user, slot, out var item) && HasComp<AbductorMessageDeviceComponent>(item))
            {
                device = item.Value;
                return true;
            }
        }

        device = default;
        return false;
    }

    private bool CanSendMessage(EntityUid device, EntityUid user, EntityUid target, bool remote)
    {
        if (!HasComp<AbductorComponent>(user) || !HasComp<AbductorMessageDeviceComponent>(device)
            || !TryComp<AbductorVictimComponent>(target, out var victim) || !victim.WasImplanted
            || !_blocker.CanInteract(user, target) || !_blocker.CanInstrumentInteract(user, device, target))
            return false;

        EntityUid viewer;
        if (remote)
        {
            viewer = _mover.GetEffectiveMover(user);
            if (!_abductor.IsUsersObservationEye(viewer, user)
                || !TryFindPocketDevice(user, out var pocketDevice) || pocketDevice != device)
                return false;
        }
        else
        {
            viewer = user;
            if (!_hands.TryGetActiveItem(user, out var held) || held != device)
                return false;
        }

        // Глаз наблюдения видит сквозь стены, а обычный обзор персонажа ими ограничен.
        var mask = remote ? CollisionGroup.None : CollisionGroup.Opaque;
        return _interaction.InRangeUnobstructed(viewer, target, range: SightRange, collisionMask: mask);
    }

    private bool TryOpenMessage(EntityUid device, EntityUid user, EntityUid target, bool remote)
    {
        if (!CanSendMessage(device, user, target, remote) || !TryComp<ActorComponent>(user, out var actor))
            return false;

        var session = actor.PlayerSession;
        _dialog.OpenDialog<LongString>(session,
            Loc.GetString("abductor-message-dialog-title"),
            Loc.GetString("abductor-message-dialog-prompt"),
            input => TrySendMessage(device, user, target, remote, session, input.String));
        return true;
    }

    private void TrySendMessage(EntityUid device, EntityUid user, EntityUid target, bool remote, ICommonSession session, string message)
    {
        message = message.Trim();
        if (message.Length == 0 || session.AttachedEntity != user || !CanSendMessage(device, user, target, remote)
            || !TryComp<ActorComponent>(target, out var recipient))
            return;

        _chat.DispatchServerMessage(recipient.PlayerSession, Loc.GetString("abductor-message-received", ("message", message)));
        _popup.PopupEntity(Loc.GetString("abductor-message-sent"), user, user);
    }
}
