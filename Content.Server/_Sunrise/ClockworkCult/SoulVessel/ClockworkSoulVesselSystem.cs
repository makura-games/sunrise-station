using Content.Server._Sunrise.ClockworkCult.Silicons;
using Content.Server.Administration.Managers;
using Content.Server.Ghost.Roles;
using Content.Server.Ghost.Roles.Components;
using Content.Server.Roles;
using Content.Shared._Sunrise.ClockworkCult;
using Content.Shared._Sunrise.ClockworkCult.Components;
using Content.Shared._Sunrise.CollectiveMind;
using Content.Shared._Sunrise.FactionEquipment.Components;
using Content.Shared.Bible.Components;
using Content.Shared.Body.Components;
using Content.Shared.DoAfter;
using Content.Shared.Ghost.Roles.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Interaction.Events;
using Content.Shared.Inventory;
using Content.Shared.Mind;
using Content.Shared.Mind.Components;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.NPC.Prototypes;
using Content.Shared.NPC.Systems;
using Content.Shared.Popups;
using Content.Shared.Roles;
using Content.Shared.Silicons.Borgs.Components;
using Content.Shared.Verbs;
using Robust.Server.Audio;
using Robust.Shared.Containers;
using Robust.Shared.Enums;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.Server._Sunrise.ClockworkCult.SoulVessel;

/// <summary>
/// Server system managing soul vessels: ghost role activation, soul capture from dead/critical mobs or brains,
/// Bible exorcism, verb filtering, and silicon conversion on borg insertion.
/// </summary>
public sealed partial class ClockworkSoulVesselSystem : EntitySystem
{
    [Dependency] private SharedMindSystem _mind = default!;
    [Dependency] private SharedRoleSystem _roles = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private AudioSystem _audio = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private ToggleableGhostRoleSystem _toggleableGhostRole = default!;
    [Dependency] private NpcFactionSystem _faction = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private ISharedPlayerManager _player = default!;
    [Dependency] private IAdminManager _admin = default!;
    [Dependency] private ClockworkCultistSystem _cultist = default!;
    [Dependency] private ClockworkBorgUpgradeSystem _borgUpgrade = default!;

    [Dependency] private EntityQuery<ClockworkCultistComponent> _cultistQuery = default!;
    [Dependency] private EntityQuery<ClockworkSoulVesselComponent> _vesselQuery = default!;
    [Dependency] private EntityQuery<CogscarabComponent> _scarabQuery = default!;
    [Dependency] private EntityQuery<MobStateComponent> _mobStateQuery = default!;
    [Dependency] private EntityQuery<BrainComponent> _brainQuery = default!;
    [Dependency] private EntityQuery<BorgBrainComponent> _borgBrainQuery = default!;
    [Dependency] private EntityQuery<BibleComponent> _bibleQuery = default!;
    [Dependency] private EntityQuery<BibleUserComponent> _bibleUserQuery = default!;
    [Dependency] private EntityQuery<ToggleableGhostRoleComponent> _toggleableQuery = default!;
    [Dependency] private EntityQuery<TransformComponent> _xformQuery = default!;

    private static readonly ProtoId<NpcFactionPrototype> ClockworkFactionId = "ClockworkCult";
    private static readonly ProtoId<NpcFactionPrototype> NanoTrasenFactionId = "NanoTrasen";
    private static readonly EntProtoId MindRoleCultistPrototypeId = "MindRoleClockworkCultist";

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<ClockworkSoulVesselComponent, UseInHandEvent>(OnUseInHand, before: [typeof(ToggleableGhostRoleSystem)]);
        SubscribeLocalEvent<ClockworkSoulVesselComponent, GetVerbsEvent<ActivationVerb>>(OnGetVerbs, after: [typeof(ToggleableGhostRoleSystem)]);
        SubscribeLocalEvent<ClockworkSoulVesselComponent, AfterInteractEvent>(OnAfterInteract);
        SubscribeLocalEvent<ClockworkSoulVesselComponent, InteractUsingEvent>(OnInteractUsing);
        SubscribeLocalEvent<ClockworkSoulVesselComponent, SoulVesselCaptureDoAfterEvent>(OnCaptureDoAfter);
        SubscribeLocalEvent<ClockworkSoulVesselComponent, SoulVesselExorcismDoAfterEvent>(OnExorcismDoAfter);
        SubscribeLocalEvent<ClockworkSoulVesselComponent, MindAddedMessage>(OnMindAdded);
        SubscribeLocalEvent<ClockworkSoulVesselComponent, EntGotInsertedIntoContainerMessage>(OnVesselGotInserted);
    }

    private void OnGetVerbs(Entity<ClockworkSoulVesselComponent> ent, ref GetVerbsEvent<ActivationVerb> args)
    {
        if (!_toggleableQuery.TryGetComponent(ent.Owner, out var toggleable))
            return;

        var wipeText = Loc.GetString(toggleable.WipeVerbText);
        var stopText = Loc.GetString(toggleable.StopSearchVerbText);

        var isAuthorized = _admin.IsAdmin(args.User) || (_cultistQuery.HasComp(args.User) && !_scarabQuery.HasComp(args.User));
        if (!isAuthorized)
        {
            args.Verbs.RemoveWhere(v => v.Text == wipeText || v.Text == stopText);
            return;
        }

        // При стирании души культистом или админом предварительно снимаем культовую роль с Mind
        if (args.Verbs.TryGetValue(new ActivationVerb { Text = wipeText }, out var existingWipe))
        {
            var user = args.User;
            var uid = ent.Owner;
            var popupLoc = toggleable.WipeVerbPopup;
            args.Verbs.Remove(existingWipe);
            args.Verbs.Add(new ActivationVerb
            {
                Text = wipeText,
                Icon = existingWipe.Icon,
                Priority = existingWipe.Priority,
                Act = () =>
                {
                    if (Deleted(uid) || !_mind.TryGetMind(uid, out var mindId, out var mind))
                        return;

                    _cultist.TryDeconvertCultist(uid);
                    _mind.TransferTo(mindId, null, mind: mind);
                    _popup.PopupEntity(Loc.GetString(popupLoc), uid, user, PopupType.Large);
                }
            });
        }
    }

    private void OnUseInHand(Entity<ClockworkSoulVesselComponent> ent, ref UseInHandEvent args)
    {
        if (args.Handled)
            return;

        TryActivateVessel(ent, args.User);
        // Блокируем прямой вызов ToggleableGhostRoleSystem для не-культистов и при отказе
        args.Handled = true;
    }

    public bool TryActivateVessel(Entity<ClockworkSoulVesselComponent> vessel, EntityUid user)
    {
        if (!CanActivateVessel(vessel, user))
            return false;

        DoActivateVessel(vessel, user);
        return true;
    }

    public bool CanActivateVessel(Entity<ClockworkSoulVesselComponent> vessel, EntityUid user, bool quiet = false)
    {
        if (!_cultistQuery.HasComp(user) || _scarabQuery.HasComp(user))
        {
            if (!quiet)
                _popup.PopupEntity(Loc.GetString("clockwork-soul-vessel-not-cultist"), vessel.Owner, user, PopupType.SmallCaution);
            return false;
        }

        if (_mind.TryGetMind(vessel.Owner, out _, out _))
        {
            if (!quiet)
                _popup.PopupEntity(Loc.GetString("clockwork-soul-vessel-full"), vessel.Owner, user, PopupType.Medium);
            return false;
        }

        if (HasComp<GhostTakeoverAvailableComponent>(vessel.Owner))
        {
            if (!quiet)
                _popup.PopupEntity(Loc.GetString("clockwork-soul-vessel-searching-already"), vessel.Owner, user, PopupType.Medium);
            return false;
        }

        return true;
    }

    private void DoActivateVessel(Entity<ClockworkSoulVesselComponent> vessel, EntityUid user)
    {
        _toggleableGhostRole.ActivateGhostRole(vessel.Owner);
        _appearance.SetData(vessel.Owner, ToggleableGhostRoleVisuals.Status, ToggleableGhostRoleStatus.Searching);
        _popup.PopupEntity(Loc.GetString("clockwork-soul-vessel-start-search"), vessel.Owner, user);
    }

    private void OnAfterInteract(Entity<ClockworkSoulVesselComponent> ent, ref AfterInteractEvent args)
    {
        if (args.Handled || !args.CanReach || args.Target is not { } target)
            return;

        if (TryStartCapture(ent, args.User, target))
            args.Handled = true;
    }

    public bool TryStartCapture(Entity<ClockworkSoulVesselComponent> vessel, EntityUid user, EntityUid target)
    {
        if (!CanCaptureSoul(vessel, user, target, out var isBrain))
            return false;

        return DoStartCapture(vessel, user, target, isBrain);
    }

    public bool CanCaptureSoul(Entity<ClockworkSoulVesselComponent> vessel, EntityUid user, EntityUid target, out bool isBrain, bool quiet = false)
    {
        isBrain = false;

        if (TerminatingOrDeleted(vessel.Owner) || EntityManager.IsQueuedForDeletion(vessel.Owner) ||
            TerminatingOrDeleted(target) || EntityManager.IsQueuedForDeletion(target))
            return false;

        if (target == vessel.Owner || target == user || _vesselQuery.HasComp(target))
            return false;

        if (!_cultistQuery.HasComp(user) || _scarabQuery.HasComp(user))
        {
            if (!quiet)
                _popup.PopupEntity(Loc.GetString("clockwork-soul-vessel-not-cultist"), vessel.Owner, user, PopupType.SmallCaution);
            return false;
        }

        if (_mind.TryGetMind(vessel.Owner, out _, out _))
        {
            if (!quiet)
                _popup.PopupEntity(Loc.GetString("clockwork-soul-vessel-full"), vessel.Owner, user, PopupType.Medium);
            return false;
        }

        if (HasComp<GhostTakeoverAvailableComponent>(vessel.Owner))
        {
            if (!quiet)
                _popup.PopupEntity(Loc.GetString("clockwork-soul-vessel-searching-already"), vessel.Owner, user, PopupType.Medium);
            return false;
        }

        if (_brainQuery.HasComp(target) || _borgBrainQuery.HasComp(target))
        {
            isBrain = true;
        }
        else if (_mobStateQuery.TryGetComponent(target, out var mobState))
        {
            if (!_mobState.IsDead(target, mobState) && !_mobState.IsCritical(target, mobState))
            {
                if (!quiet)
                    _popup.PopupEntity(Loc.GetString("clockwork-soul-vessel-target-alive"), target, user, PopupType.MediumCaution);
                return false;
            }
        }
        else
        {
            return false;
        }

        if (!_mind.TryGetMind(target, out _, out _))
        {
            if (!quiet)
                _popup.PopupEntity(Loc.GetString("clockwork-soul-vessel-target-no-soul"), target, user, PopupType.MediumCaution);
            return false;
        }

        return true;
    }

    private bool DoStartCapture(Entity<ClockworkSoulVesselComponent> vessel, EntityUid user, EntityUid target, bool isBrain)
    {
        var duration = isBrain ? vessel.Comp.CaptureBrainTime : vessel.Comp.CaptureBodyTime;
        var doAfterArgs = new DoAfterArgs(
            EntityManager,
            user,
            TimeSpan.FromSeconds(duration),
            new SoulVesselCaptureDoAfterEvent(),
            vessel.Owner,
            target: target,
            used: vessel.Owner)
        {
            BreakOnMove = true,
            BreakOnDamage = true,
            NeedHand = true,
        };

        if (!_doAfter.TryStartDoAfter(doAfterArgs))
            return false;

        _popup.PopupEntity(Loc.GetString("clockwork-soul-vessel-capture-start", ("target", target)), target, user);
        return true;
    }

    private void OnCaptureDoAfter(Entity<ClockworkSoulVesselComponent> ent, ref SoulVesselCaptureDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled || args.Target is not { } target)
            return;

        if (!CanCaptureSoul(ent, args.User, target, out var isBrain))
            return;

        if (!_mind.TryGetMind(target, out var mindId, out var mindComp))
            return;

        args.Handled = true;
        // Резервируем душу до переноса разума и запуска роли призрака.
        QueueDel(target);

        var hasActiveSession = mindComp.UserId != null &&
                               _player.TryGetSessionById(mindComp.UserId.Value, out var session) &&
                               session.Status != SessionStatus.Disconnected;

        if (hasActiveSession)
        {
            // Вытаскиваем игрока (в т.ч. вышедшего в призрака) прямо в сосуд; OnMindAdded сам вызовет InitVesselCultist
            _mind.TransferTo(mindId, ent.Owner, ghostCheckOverride: true);
        }
        else
        {
            // При оффлайне не переносим старый Mind, чтобы HasMind остался false и роль не забрикалась для призраков
            _toggleableGhostRole.ActivateGhostRole(ent.Owner);
            _appearance.SetData(ent.Owner, ToggleableGhostRoleVisuals.Status, ToggleableGhostRoleStatus.Searching);
        }

        if (!isBrain)
        {
            DropAllItems(target);
            var targetCoords = _xformQuery.GetComponent(target).Coordinates;
            Spawn(ent.Comp.AshPrototype, targetCoords);
        }

        _popup.PopupEntity(Loc.GetString("clockwork-soul-vessel-capture-success"), ent.Owner, args.User, PopupType.Medium);
    }

    private void DropAllItems(EntityUid target)
    {
        if (_inventory.TryGetContainerSlotEnumerator(target, out var enumerator))
        {
            while (enumerator.NextItem(out var item, out var slot))
            {
                _inventory.TryUnequip(target, slot.Name, silent: true, force: true);
                _transform.DropNextTo(item, target);
            }
        }

        var heldBuffer = new List<EntityUid>();
        foreach (var held in _hands.EnumerateHeld(target))
            heldBuffer.Add(held);

        foreach (var held in heldBuffer)
        {
            _hands.TryDrop(target, held, checkActionBlocker: false);
        }
    }

    private void OnInteractUsing(Entity<ClockworkSoulVesselComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled)
            return;

        if (TryStartExorcism(ent, args.User, args.Used))
            args.Handled = true;
    }

    public bool TryStartExorcism(Entity<ClockworkSoulVesselComponent> vessel, EntityUid user, EntityUid used)
    {
        if (!CanExorciseVessel(vessel, user, used))
            return false;

        return DoStartExorcism(vessel, user, used);
    }

    public bool CanExorciseVessel(Entity<ClockworkSoulVesselComponent> vessel, EntityUid user, EntityUid used, bool quiet = false)
    {
        if (!_bibleQuery.HasComp(used) || !_bibleUserQuery.HasComp(user) || _cultistQuery.HasComp(user))
            return false;

        if (!_mind.TryGetMind(vessel.Owner, out _, out _) && !HasComp<GhostTakeoverAvailableComponent>(vessel.Owner))
        {
            if (!quiet)
                _popup.PopupEntity(Loc.GetString("clockwork-soul-vessel-exorcise-empty"), vessel.Owner, user, PopupType.SmallCaution);
            return false;
        }

        return true;
    }

    private bool DoStartExorcism(Entity<ClockworkSoulVesselComponent> vessel, EntityUid user, EntityUid used)
    {
        var doAfterArgs = new DoAfterArgs(
            EntityManager,
            user,
            TimeSpan.FromSeconds(vessel.Comp.ExorcismTime),
            new SoulVesselExorcismDoAfterEvent(),
            vessel.Owner,
            target: vessel.Owner,
            used: used)
        {
            BreakOnMove = true,
            BreakOnDamage = true,
            NeedHand = true,
        };

        if (!_doAfter.TryStartDoAfter(doAfterArgs))
            return false;

        {
            if (vessel.Comp.ExorcismSound != null)
                _audio.PlayPvs(vessel.Comp.ExorcismSound, vessel.Owner);

            _popup.PopupEntity(Loc.GetString("clockwork-soul-vessel-exorcise-start"), vessel.Owner, user);
        }
        return true;
    }

    private void OnExorcismDoAfter(Entity<ClockworkSoulVesselComponent> ent, ref SoulVesselExorcismDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled || args.Used is not { } used)
            return;

        if (!CanExorciseVessel(ent, args.User, used))
            return;

        args.Handled = true;

        if (_mind.TryGetMind(ent.Owner, out var mindId, out _))
        {
            var coords = _transform.GetMoverCoordinates(ent.Owner);
            _cultist.TryDeconvertCultist(ent.Owner);
            var posibrain = Spawn(ent.Comp.PositronicBrainPrototype, coords);
            _mind.TransferTo(mindId, posibrain, ghostCheckOverride: true);

            _popup.PopupEntity(Loc.GetString("clockwork-soul-vessel-exorcise-success"), args.User, args.User, PopupType.Medium);
            // Удаляем старый сосуд, чтобы исключить дублирование позитронных мозгов
            QueueDel(ent.Owner);
        }
        else
        {
            _toggleableGhostRole.Wipe(ent.Owner);
            _popup.PopupEntity(Loc.GetString("clockwork-soul-vessel-exorcise-searching-stopped"), ent.Owner, args.User, PopupType.Medium);
        }
    }

    private void OnMindAdded(Entity<ClockworkSoulVesselComponent> ent, ref MindAddedMessage args)
    {
        InitVesselCultist(ent.Owner);
    }

    public void InitVesselCultist(EntityUid vessel)
    {
        EnsureComp<ClockworkCultistComponent>(vessel);

        if (_mind.TryGetMind(vessel, out var mindId, out _) && !_roles.MindHasRole<ClockworkCultistRoleComponent>(mindId))
        {
            _roles.MindAddRole(mindId, MindRoleCultistPrototypeId);
        }

        _appearance.SetData(vessel, ToggleableGhostRoleVisuals.Status, ToggleableGhostRoleStatus.On);
        _popup.PopupEntity(Loc.GetString("clockwork-altar-belong-to-me"), vessel, vessel, PopupType.Large);
    }

    private void OnVesselGotInserted(Entity<ClockworkSoulVesselComponent> ent, ref EntGotInsertedIntoContainerMessage args)
    {
        var container = args.Container;
        if (!TryComp<BorgChassisComponent>(container.Owner, out var chassis) || container.ID != chassis.BrainContainerId)
            return;

        if (!_mind.TryGetMind(container.Owner, out _, out _) && !_mind.TryGetMind(ent.Owner, out _, out _))
            return;

        _borgUpgrade.ConvertBorgFromVessel((container.Owner, chassis), ent.Comp);
    }
}
