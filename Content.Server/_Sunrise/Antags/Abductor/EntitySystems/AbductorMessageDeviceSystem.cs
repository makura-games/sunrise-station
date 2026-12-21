using Content.Server.Administration;
using Content.Server.Chat.Managers;
using Content.Server.CharacterInfo;
using Content.Shared._Sunrise.Antags.Abductor;
using Content.Shared.ActionBlocker;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Interaction.Events;
using Content.Shared.Inventory;
using Content.Shared.Movement.Systems;
using Content.Shared.Mindshield;
using Content.Shared.Physics;
using Content.Shared.Popups;
using Content.Shared.Objectives;
using Robust.Server.Audio;
using Robust.Shared.Audio;
using Robust.Shared.Player;
using Robust.Shared.Random;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Server._Sunrise.Antags.Abductor;

/// <summary>
/// Позволяет отправлять скрытые послания и управлять жертвами с вживлённой железой.
/// </summary>
[RegisterComponent]
public sealed partial class AbductorMessageDeviceComponent : Component
{
    [DataField] public bool ControlMode;
}

[RegisterComponent]
public sealed partial class AbductorControlOrderComponent : Component
{
    public string? Order;
    public bool Resisted;
    public TimeSpan ExpiresAt;
    public TimeSpan NextOrderAt;
}

[RegisterComponent]
public sealed partial class AbductorMessageCooldownComponent : Component
{
    public TimeSpan NextMessageAt;
}

[ByRefEvent]
public readonly record struct AbductorCharacterInfoEvent(Dictionary<string, List<ObjectiveInfo>> Objectives);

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
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private CharacterInfoSystem _characterInfo = default!;
    [Dependency] private AudioSystem _audio = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private MindShieldSystem _mindShield = default!;

    private const float SightRange = 14f;
    private static readonly SoundSpecifier MessageSound = new SoundPathSpecifier("/Audio/_Sunrise/Abductor/abductor_telepathic.ogg");
    private float _orderUpdateAccumulator;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<AbductorMessageDeviceComponent, ComponentStartup>(OnStartup);
        SubscribeLocalEvent<AbductorMessageDeviceComponent, AfterInteractEvent>(OnInteract);
        SubscribeLocalEvent<AbductorMessageDeviceComponent, UseInHandEvent>(OnSwitchMode);
        SubscribeLocalEvent<AbductorControlOrderComponent, AbductorCharacterInfoEvent>(OnCharacterInfo);
        SubscribeLocalEvent<AbductorSendMessageActionEvent>(OnEyeMessage);
    }

    private void OnStartup(Entity<AbductorMessageDeviceComponent> ent, ref ComponentStartup args)
    {
        _appearance.SetData(ent, AbductorMessageDeviceVisuals.ControlMode, ent.Comp.ControlMode);
    }

    private void OnSwitchMode(Entity<AbductorMessageDeviceComponent> ent, ref UseInHandEvent args)
    {
        if (args.Handled || !HasComp<AbductorComponent>(args.User)
            || !_hands.TryGetActiveItem(args.User, out var held) || held != ent.Owner)
            return;

        ent.Comp.ControlMode = !ent.Comp.ControlMode;
        _appearance.SetData(ent, AbductorMessageDeviceVisuals.ControlMode, ent.Comp.ControlMode);
        _popup.PopupEntity(Loc.GetString(ent.Comp.ControlMode ? "abductor-message-mode-control" : "abductor-message-mode-message"), args.User, args.User);
        args.Handled = true;
    }

    private void OnCharacterInfo(Entity<AbductorControlOrderComponent> ent, ref AbductorCharacterInfoEvent args)
    {
        if (ent.Comp.Order == null || _timing.CurTime >= ent.Comp.ExpiresAt)
            return;

        args.Objectives[Loc.GetString("abductor-control-objective-group")] = new List<ObjectiveInfo>
        {
            new(Loc.GetString(ent.Comp.Resisted ? "abductor-control-resisted-objective-title" : "abductor-control-objective-title"), ent.Comp.Order,
                new SpriteSpecifier.Texture(new ResPath("/Textures/Interface/VerbIcons/examine.svg.192dpi.png")), 0f),
        };
    }

    private void OnInteract(Entity<AbductorMessageDeviceComponent> ent, ref AfterInteractEvent args)
    {
        if (args.Handled || args.Target is not { } target)
            return;

        if (TryOpenMessage(ent, args.User, target, false))
            args.Handled = true;
        else if (HasComp<AbductorComponent>(args.User))
            _popup.PopupEntity(Loc.GetString(!ent.Comp.ControlMode && IsMessageOnCooldown(target)
                ? "abductor-message-cooldown"
                : "abductor-message-invalid-target"), args.User, args.User);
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
            _popup.PopupEntity(Loc.GetString(!Comp<AbductorMessageDeviceComponent>(device).ControlMode && IsMessageOnCooldown(args.Target)
                ? "abductor-message-cooldown"
                : "abductor-message-invalid-target"), args.Performer, args.Performer);
    }

    private bool IsMessageOnCooldown(EntityUid target)
    {
        return TryComp<AbductorMessageCooldownComponent>(target, out var cooldown)
            && _timing.CurTime < cooldown.NextMessageAt;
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

    private bool CanSendMessage(EntityUid device, EntityUid user, EntityUid target, bool remote, bool control)
    {
        if (!HasComp<AbductorComponent>(user) || !HasComp<AbductorMessageDeviceComponent>(device)
            || !_blocker.CanInteract(user, target) || !_blocker.CanInstrumentInteract(user, device, target))
            return false;

        if (control && (!TryComp<AbductorVictimComponent>(target, out var victim) || !victim.WasImplanted
                        || victim.Organ == AbductorOrganType.None
                        || (TryComp<AbductorControlOrderComponent>(target, out var order) && _timing.CurTime < order.NextOrderAt)))
            return false;

        if (!control && IsMessageOnCooldown(target))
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
        if (!TryComp<AbductorMessageDeviceComponent>(device, out var deviceComp))
            return false;

        var control = deviceComp.ControlMode;
        if (!CanSendMessage(device, user, target, remote, control) || !TryComp<ActorComponent>(user, out var actor))
            return false;

        var session = actor.PlayerSession;
        _dialog.OpenDialog<LongString>(session,
            Loc.GetString(control ? "abductor-control-dialog-title" : "abductor-message-dialog-title"),
            Loc.GetString(control ? "abductor-control-dialog-prompt" : "abductor-message-dialog-prompt"),
            input => TrySendMessage(device, user, target, remote, control, session, input.String));
        return true;
    }

    private void TrySendMessage(EntityUid device, EntityUid user, EntityUid target, bool remote, bool control, ICommonSession session, string message)
    {
        message = message.Trim();
        if (message.Length is 0 or > 512 || session.AttachedEntity != user
            || !TryComp<AbductorMessageDeviceComponent>(device, out var deviceComp) || deviceComp.ControlMode != control
            || !CanSendMessage(device, user, target, remote, control)
            || !TryComp<ActorComponent>(target, out var recipient))
            return;

        var messageKey = "abductor-message-received";
        if (control)
        {
            _mindShield.GetMindshieldStatus(target, out var mindShielded, out _);
            messageKey = mindShielded ? "abductor-control-resisted" : "abductor-control-received";
            var order = EnsureComp<AbductorControlOrderComponent>(target);
            order.Order = message;
            order.Resisted = mindShielded;
            order.ExpiresAt = _timing.CurTime + TimeSpan.FromMinutes(_random.Next(5, 31));
            order.NextOrderAt = _timing.CurTime + TimeSpan.FromMinutes(20);
            _characterInfo.SendCharacterInfo(target, recipient.PlayerSession);
        }
        else
        {
            var cooldown = HasComp<AbductorVictimComponent>(target) ? 15 : 45;
            EnsureComp<AbductorMessageCooldownComponent>(target).NextMessageAt = _timing.CurTime + TimeSpan.FromSeconds(cooldown);
        }

        _chat.DispatchServerMessage(recipient.PlayerSession, Loc.GetString(messageKey, ("message", message)));
        _audio.PlayGlobal(MessageSound, recipient.PlayerSession);
        _popup.PopupEntity(Loc.GetString("abductor-message-sent"), user, user);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        _orderUpdateAccumulator += frameTime;
        if (_orderUpdateAccumulator < 1f)
            return;

        _orderUpdateAccumulator = 0f;
        var query = EntityQueryEnumerator<AbductorControlOrderComponent>();
        while (query.MoveNext(out var uid, out var order))
        {
            if (order.Order != null && _timing.CurTime >= order.ExpiresAt)
            {
                order.Order = null;
                if (TryComp<ActorComponent>(uid, out var actor))
                {
                    _characterInfo.SendCharacterInfo(uid, actor.PlayerSession);
                    _popup.PopupEntity(Loc.GetString("abductor-control-expired-popup"), uid, uid, PopupType.Medium);
                    _chat.DispatchServerMessage(actor.PlayerSession, Loc.GetString("abductor-control-expired-chat"));
                }
            }
        }
    }
}
