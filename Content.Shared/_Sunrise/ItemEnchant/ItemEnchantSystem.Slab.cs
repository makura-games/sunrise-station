using Content.Shared.Bible.Components;
using Content.Shared._Sunrise.ClockworkCult;
using Content.Shared._Sunrise.ClockworkCult.Components;
using Content.Shared._Sunrise.Disguise;
using Content.Shared._Sunrise.WorldConversion;
using Content.Shared.Body.Components;
using Content.Shared.Body.Systems;
using Content.Shared.Cuffs;
using Content.Shared.Cuffs.Components;
using Content.Shared.Damage;
using Content.Shared.Damage.Systems;
using Content.Shared.DoAfter;
using Content.Shared.Doors.Components;
using Content.Shared.Doors.Systems;
using Content.Shared.Emp;
using Content.Shared.Interaction;
using Content.Shared.Interaction.Events;
using Content.Shared.Lock;
using Content.Shared.Mobs.Systems;
using Content.Shared.Silicons.Borgs.Components;
using Content.Shared.StatusEffect;
using Content.Shared.Storage.Components;
using Content.Shared.Storage.EntitySystems;
using Content.Shared.Stunnable;
using Robust.Shared.Audio;
using Robust.Shared.Map;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;
using Content.Shared._Sunrise.RadialSelector;

namespace Content.Shared._Sunrise.ItemEnchant;

public sealed partial class ItemEnchantSystem
{
    [Dependency] private SharedStunSystem _stun = default!;
    [Dependency] private StatusEffectsSystem _statusEffects = default!;
    [Dependency] private SharedEmpSystem _emp = default!;
    [Dependency] private SharedDoorSystem _door = default!;
    [Dependency] private LockSystem _lock = default!;
    [Dependency] private SharedEntityStorageSystem _entityStorage = default!;
    [Dependency] private SharedCuffableSystem _cuffable = default!;
    [Dependency] private WorldConversionSystem _worldConversion = default!;
    [Dependency] private DamageableSystem _damageable = default!;
    [Dependency] private BloodstreamSystem _bloodstream = default!;
    [Dependency] private DisguiseSystem _disguise = default!;
    [Dependency] private MobStateSystem _mobState = default!;

    [Dependency] private EntityQuery<DoorComponent> _doorQuery = default!;
    [Dependency] private EntityQuery<DoorBoltComponent> _doorBoltQuery = default!;
    [Dependency] private EntityQuery<LockComponent> _lockQuery = default!;
    [Dependency] private EntityQuery<EntityStorageComponent> _storageQuery = default!;
    [Dependency] private EntityQuery<CuffableComponent> _cuffableQuery = default!;
    [Dependency] private EntityQuery<DisguisableComponent> _disguisableQuery = default!;

    public static readonly ProtoId<ItemEnchantPrototype> SlabStun = "ClockworkEnchantSlabStun";
    public static readonly ProtoId<ItemEnchantPrototype> SlabKnock = "ClockworkEnchantSlabKnock";
    public static readonly ProtoId<ItemEnchantPrototype> SlabHeal = "ClockworkEnchantSlabHeal";
    public static readonly ProtoId<ItemEnchantPrototype> SlabHide = "ClockworkEnchantSlabHide";
    public static readonly ProtoId<ItemEnchantPrototype> SlabReform = "ClockworkEnchantSlabReform";
    public static readonly ProtoId<ItemEnchantPrototype> SlabTeleport = "ClockworkEnchantSlabTeleport";

    private static readonly SoundSpecifier TeleportSound = new SoundPathSpecifier("/Audio/Effects/phasein.ogg");
    private static readonly SoundSpecifier KnockSound = new SoundPathSpecifier("/Audio/Magic/knock.ogg");
    private static readonly SoundSpecifier ReformSound = new SoundPathSpecifier("/Audio/_Sunrise/ClockworkCult/invoke_general.ogg");
    private static readonly EntProtoId SparkEffectPrototype = "EffectSparks";

    private void InitializeSlab()
    {
        SubscribeLocalEvent<ClockworkSlabComponent, AfterInteractEvent>(OnSlabAfterInteract);
        SubscribeLocalEvent<ClockworkSlabComponent, UseInHandEvent>(OnSlabUseInHand);

        SubscribeLocalEvent<ClockworkSlabComponent, ClockworkSlabReformDoAfterEvent>(OnSlabReformDoAfter);
        SubscribeLocalEvent<ClockworkSlabComponent, ClockworkSlabTeleportDoAfterEvent>(OnSlabTeleportDoAfter);
        SubscribeLocalEvent<ClockworkSlabComponent, ClockworkSlabShortTeleportDoAfterEvent>(OnSlabShortTeleportDoAfter);

        SubscribeLocalEvent<ClockworkSlabComponent, ClockworkTeleportSelectMessage>(OnTeleportSelect);
        SubscribeLocalEvent<ClockworkSlabComponent, ClockworkDisguiseSelectMessage>(OnDisguiseSelect);
        SubscribeLocalEvent<ClockworkSlabComponent, RadialSelectorSelectedMessage>(OnSlabRadialSelected);
    }

    private void OnSlabAfterInteract(Entity<ClockworkSlabComponent> slab, ref AfterInteractEvent args)
    {
        if (args.Handled || !args.CanReach)
            return;

        if (!_activeEnchantQuery.TryGetComponent(slab.Owner, out var activeEnchant))
            return;

        if (args.Target is { } target)
        {
            if (activeEnchant.EnchantId == SlabStun)
            {
                if (TryHandleSlabStun(slab.Owner, activeEnchant, target, args.User))
                    args.Handled = true;
                return;
            }
            if (activeEnchant.EnchantId == SlabKnock)
            {
                if (TryHandleSlabKnock(slab.Owner, activeEnchant, target, args.User))
                    args.Handled = true;
                return;
            }
            if (activeEnchant.EnchantId == SlabHeal)
            {
                if (TryHandleSlabHeal(slab.Owner, activeEnchant, target, args.User))
                    args.Handled = true;
                return;
            }
            if (activeEnchant.EnchantId == SlabHide)
            {
                if (TryHandleSlabHide(slab.Owner, activeEnchant, target, args.User))
                    args.Handled = true;
                return;
            }
        }

        if (activeEnchant.EnchantId == SlabReform)
        {
            StartSlabReform(slab.Owner, args.ClickLocation, args.User);
            args.Handled = true;
            return;
        }

        if (activeEnchant.EnchantId == SlabTeleport)
        {
            if (TryStartShortTeleport(slab.Owner, args.ClickLocation, args.User))
                args.Handled = true;
        }
    }

    private void OnSlabUseInHand(Entity<ClockworkSlabComponent> slab, ref UseInHandEvent args)
    {
        if (args.Handled)
            return;

        if (!_activeEnchantQuery.TryGetComponent(slab.Owner, out var activeEnchant))
        {
            if (_enchantableQuery.TryGetComponent(slab.Owner, out var enchantable))
            {
                OpenEnchantSelectionMenu(slab.Owner, (slab.Owner, enchantable), args.User);
                args.Handled = true;
            }
            return;
        }

        if (activeEnchant.EnchantId == SlabTeleport)
        {
            if (TryOpenTeleportMenu(slab.Owner, args.User))
                args.Handled = true;
        }
        else if (activeEnchant.EnchantId == SlabHeal)
        {
            if (TryHandleSlabHeal(slab.Owner, activeEnchant, args.User, args.User))
                args.Handled = true;
        }
        else if (activeEnchant.EnchantId == SlabReform)
        {
            StartSlabReform(slab.Owner, _transform.GetMoverCoordinates(args.User), args.User);
            args.Handled = true;
        }
        else if (_enchantableQuery.TryGetComponent(slab.Owner, out var enchantable))
        {
            OpenEnchantSelectionMenu(slab.Owner, (slab.Owner, enchantable), args.User);
            args.Handled = true;
        }
    }

    #region Slab Stun

    private bool TryHandleSlabStun(EntityUid slab, ActiveItemEnchantComponent activeEnchant, EntityUid target, EntityUid user)
    {
        if (_mobState.IsDead(target) || _cultistQuery.HasComponent(target))
            return false;

        if (HasComp<BibleUserComponent>(target))
        {
            _popup.PopupEntity(Loc.GetString("clockwork-slab-stun-blocked"), target, user);
            DeductCharge((slab, activeEnchant), 1, user);
            return true;
        }

        if (!_net.IsServer)
            return true;

        _stun.TryKnockdown(target, TimeSpan.FromSeconds(5));
        _stun.TryAddParalyzeDuration(target, TimeSpan.FromSeconds(5));
        _statusEffects.TryAddStatusEffect(target, "Muted", TimeSpan.FromSeconds(8), true);
        _statusEffects.TryAddStatusEffect(target, "Stutter", TimeSpan.FromSeconds(15), true);

        if (HasComp<BorgChassisComponent>(target))
        {
            var coords = _transform.GetMapCoordinates(target);
            _emp.EmpPulse(coords, 2f, 5000f, TimeSpan.FromSeconds(10), user);
        }

        _audio.PlayPvs(ReformSound, target);
        _popup.PopupEntity(Loc.GetString("clockwork-slab-stun-success", ("target", target)), target, user);
        DeductCharge((slab, activeEnchant), 1, user);
        return true;
    }

    #endregion

    #region Slab Knock

    private bool TryHandleSlabKnock(EntityUid slab, ActiveItemEnchantComponent activeEnchant, EntityUid target, EntityUid user)
    {
        var handled = false;

        if (_doorQuery.TryGetComponent(target, out var door))
        {
            if (_doorBoltQuery.TryGetComponent(target, out var bolt))
                _door.SetBoltsDown((target, bolt), false, user);

            if (door.State == DoorState.Welded)
                _door.SetState(target, DoorState.Closed, door);

            _door.StartOpening(target, door, user);
            handled = true;
        }
        else if (_storageQuery.TryGetComponent(target, out var storage))
        {
            if (_lockQuery.TryGetComponent(target, out var lockComp))
                _lock.Unlock(target, user, lockComp);

            _entityStorage.OpenStorage((target, storage), user);
            handled = true;
        }
        else if (_cuffableQuery.TryGetComponent(target, out var cuffable))
        {
            if (_cuffable.TryGetLastCuff((target, cuffable), out var cuff))
            {
                _cuffable.Uncuff(target, user, cuff.Value);
                handled = true;
            }
        }

        if (handled)
        {
            _audio.PlayPvs(KnockSound, target);
            _popup.PopupEntity(Loc.GetString("clockwork-slab-knock-success", ("target", target)), target, user);
            DeductCharge((slab, activeEnchant), 1, user);
            return true;
        }

        return false;
    }

    #endregion

    #region Slab Reform

    private void StartSlabReform(EntityUid slab, EntityCoordinates targetCoords, EntityUid user)
    {
        var ev = new ClockworkSlabReformDoAfterEvent();
        var doAfterArgs = new DoAfterArgs(EntityManager, user, TimeSpan.FromSeconds(1.5), ev, slab, target: slab, used: slab)
        {
            BreakOnMove = true,
            BreakOnDamage = true,
            NeedHand = true,
        };

        _popup.PopupEntity(Loc.GetString("clockwork-slab-reform-channeling"), user, user);
        _doAfter.TryStartDoAfter(doAfterArgs);
    }

    private void OnSlabReformDoAfter(Entity<ClockworkSlabComponent> slab, ref ClockworkSlabReformDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled)
            return;

        if (!_activeEnchantQuery.TryGetComponent(slab.Owner, out var activeEnchant))
            return;

        if (!_net.IsServer)
        {
            args.Handled = true;
            return;
        }

        var coords = _transform.GetMoverCoordinates(args.User);
        _worldConversion.ConvertArea(coords, 1.5f, "ClockworkWorldConversion");
        _audio.PlayPvs(ReformSound, slab.Owner);

        DeductCharge((slab.Owner, activeEnchant), 1, args.User);
        args.Handled = true;
    }

    #endregion

    #region Slab Teleport

    private bool TryOpenTeleportMenu(EntityUid slab, EntityUid user)
    {
        var query = AllEntityQuery<HeraldsBeaconComponent, TransformComponent, MetaDataComponent>();
        var beacons = new List<ClockworkBeaconEntry>();

        while (query.MoveNext(out var beaconUid, out _, out var xform, out var meta))
        {
            if (!xform.Anchored)
                continue;

            if (_disguise.IsDisguised(beaconUid))
                continue;

            beacons.Add(new ClockworkBeaconEntry(GetNetEntity(beaconUid), meta.EntityName));
        }

        if (beacons.Count == 0)
        {
            _popup.PopupEntity(Loc.GetString("clockwork-slab-teleport-no-beacons"), slab, user);
            return false;
        }

        var entries = new List<RadialSelectorEntry>(beacons.Count);
        foreach (var b in beacons)
        {
            entries.Add(new RadialSelectorEntry(
                Id: b.Beacon.ToString(),
                Text: b.Name,
                Icon: new SpriteSpecifier.Rsi(new ResPath("/Textures/_Sunrise/ClockworkCult/Interface/actions_clockwork.rsi"), "beacon")
            ));
        }

        _ui.OpenUi(slab, ClockworkMagicUiKey.Teleport, user);
        _ui.SetUiState(slab, ClockworkMagicUiKey.Teleport, new RadialSelectorBuiState(entries));
        return true;
    }

    private void OnTeleportSelect(Entity<ClockworkSlabComponent> slab, ref ClockworkTeleportSelectMessage args)
    {
        HandleTeleportSelection(slab, args.Actor, args.Beacon);
    }

    private void HandleTeleportSelection(Entity<ClockworkSlabComponent> slab, EntityUid actor, NetEntity beaconNet)
    {
        _ui.CloseUi(slab.Owner, ClockworkMagicUiKey.Teleport, actor);

        var beacon = GetEntity(beaconNet);
        if (!_xformQuery.TryGetComponent(beacon, out var beaconXform) || !beaconXform.Anchored)
            return;

        var ev = new ClockworkSlabTeleportDoAfterEvent(beaconNet);
        var doAfterArgs = new DoAfterArgs(EntityManager, actor, TimeSpan.FromSeconds(1.5), ev, slab.Owner, target: slab.Owner, used: slab.Owner)
        {
            BreakOnMove = true,
            BreakOnDamage = true,
            NeedHand = true,
        };

        _popup.PopupEntity(Loc.GetString("clockwork-slab-teleport-channeling"), actor, actor);
        _doAfter.TryStartDoAfter(doAfterArgs);
    }

    private void OnSlabTeleportDoAfter(Entity<ClockworkSlabComponent> slab, ref ClockworkSlabTeleportDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled)
            return;

        if (!_activeEnchantQuery.TryGetComponent(slab.Owner, out var activeEnchant))
            return;

        var beacon = GetEntity(args.Beacon);
        if (!_xformQuery.TryGetComponent(beacon, out var beaconXform) || !beaconXform.Anchored)
            return;

        if (!_net.IsServer)
        {
            args.Handled = true;
            return;
        }

        var destination = _transform.GetMoverCoordinates(beacon);
        _transform.SetCoordinates(args.User, destination);
        _audio.PlayPvs(TeleportSound, args.User);
        Spawn(SparkEffectPrototype, destination);

        _popup.PopupEntity(Loc.GetString("clockwork-slab-teleport-success"), args.User, args.User);
        DeductCharge((slab.Owner, activeEnchant), 1, args.User);
        args.Handled = true;
    }

    private bool TryStartShortTeleport(EntityUid slab, EntityCoordinates targetCoords, EntityUid user)
    {
        var userCoords = _transform.GetMoverCoordinates(user);
        if (!userCoords.TryDistance(EntityManager, _transform, targetCoords, out var distance))
            return false;

        if (distance > 7.0f)
        {
            _popup.PopupClient(Loc.GetString("clockwork-slab-teleport-too-far"), user, user);
            return false;
        }

        if (distance < 1.0f)
        {
            _popup.PopupClient(Loc.GetString("clockwork-slab-teleport-too-close"), user, user);
            return false;
        }

        if (!_interaction.InRangeUnobstructed(user, targetCoords, range: 7.0f))
        {
            _popup.PopupClient(Loc.GetString("clockwork-slab-teleport-blocked"), user, user);
            return false;
        }

        var ev = new ClockworkSlabShortTeleportDoAfterEvent(GetNetCoordinates(targetCoords));
        var doAfterArgs = new DoAfterArgs(EntityManager, user, TimeSpan.FromSeconds(1.5), ev, slab, target: slab, used: slab)
        {
            BreakOnMove = true,
            BreakOnDamage = true,
            NeedHand = true,
        };

        _popup.PopupEntity(Loc.GetString("clockwork-slab-teleport-channeling"), user, user);
        _doAfter.TryStartDoAfter(doAfterArgs);
        return true;
    }

    private void OnSlabShortTeleportDoAfter(Entity<ClockworkSlabComponent> slab, ref ClockworkSlabShortTeleportDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled)
            return;

        if (!_activeEnchantQuery.TryGetComponent(slab.Owner, out var activeEnchant))
            return;

        if (!_net.IsServer)
        {
            args.Handled = true;
            return;
        }

        var destination = GetCoordinates(args.Destination);
        _transform.SetCoordinates(args.User, destination);
        _audio.PlayPvs(TeleportSound, args.User);
        Spawn(SparkEffectPrototype, destination);

        _popup.PopupEntity(Loc.GetString("clockwork-slab-teleport-success"), args.User, args.User);
        DeductCharge((slab.Owner, activeEnchant), 1, args.User);
        args.Handled = true;
    }

    #endregion

    #region Slab Heal

    private bool TryHandleSlabHeal(EntityUid slab, ActiveItemEnchantComponent activeEnchant, EntityUid target, EntityUid user)
    {
        if (!_cultistQuery.HasComponent(target))
        {
            _popup.PopupEntity(Loc.GetString("clockwork-slab-heal-fail-noncult"), target, user);
            return false;
        }

        if (!_net.IsServer)
            return true;

        var damage = new DamageSpecifier();
        damage.DamageDict["Blunt"] = -12;
        damage.DamageDict["Slash"] = -12;
        damage.DamageDict["Piercing"] = -11;
        damage.DamageDict["Heat"] = -35;
        damage.DamageDict["Poison"] = -35;
        damage.DamageDict["Asphyxiation"] = -50;

        _damageable.TryChangeDamage(target, damage, true, origin: user);
        _bloodstream.TryModifyBleedAmount(target, -100f);

        _audio.PlayPvs(ReformSound, target);
        _popup.PopupEntity(Loc.GetString("clockwork-slab-heal-success", ("target", target)), target, user);

        DeductCharge((slab, activeEnchant), 1, user);
        return true;
    }

    #endregion

    #region Slab Hide

    private bool TryHandleSlabHide(EntityUid slab, ActiveItemEnchantComponent activeEnchant, EntityUid target, EntityUid user)
    {
        if (!_disguisableQuery.TryGetComponent(target, out var disguisable) || disguisable.DisguisePrototypes.Count == 0)
            return false;

        var disguises = new List<ClockworkDisguiseEntry>();
        foreach (var protoId in disguisable.DisguisePrototypes)
        {
            var name = protoId.Id;
            if (_proto.TryIndex<EntityPrototype>(protoId, out var proto))
                name = proto.Name;

            disguises.Add(new ClockworkDisguiseEntry(protoId.Id, name));
        }

        var entries = new List<RadialSelectorEntry>(disguises.Count);
        foreach (var d in disguises)
        {
            entries.Add(new RadialSelectorEntry(
                Id: $"{GetNetEntity(target)}|{d.PrototypeId}",
                Text: d.Name,
                PrototypeId: d.PrototypeId
            ));
        }

        _ui.OpenUi(slab, ClockworkMagicUiKey.Disguise, user);
        _ui.SetUiState(slab, ClockworkMagicUiKey.Disguise, new RadialSelectorBuiState(entries));
        return true;
    }

    private void OnDisguiseSelect(Entity<ClockworkSlabComponent> slab, ref ClockworkDisguiseSelectMessage args)
    {
        HandleDisguiseSelection(slab, args.Actor, args.Target, args.PrototypeId);
    }

    private void OnSlabRadialSelected(Entity<ClockworkSlabComponent> slab, ref RadialSelectorSelectedMessage args)
    {
        var actor = args.Actor;

        if (args.SelectedId.Contains('|'))
        {
            var parts = args.SelectedId.Split('|');
            if (parts.Length == 2 && NetEntity.TryParse(parts[0], out var netTarget))
            {
                _ui.CloseUi(slab.Owner, ClockworkMagicUiKey.Disguise, actor);
                HandleDisguiseSelection(slab, actor, netTarget, parts[1]);
            }
        }
        else if (NetEntity.TryParse(args.SelectedId, out var beaconNet))
        {
            _ui.CloseUi(slab.Owner, ClockworkMagicUiKey.Teleport, actor);
            HandleTeleportSelection(slab, actor, beaconNet);
        }
    }

    private void HandleDisguiseSelection(Entity<ClockworkSlabComponent> slab, EntityUid actor, NetEntity netTarget, string prototypeId)
    {
        _ui.CloseUi(slab.Owner, ClockworkMagicUiKey.Disguise, actor);

        if (!_activeEnchantQuery.TryGetComponent(slab.Owner, out var activeEnchant))
            return;

        var target = GetEntity(netTarget);
        if (!_disguisableQuery.TryGetComponent(target, out var disguisable))
            return;

        if (_disguise.TryDisguise((target, disguisable), prototypeId))
        {
            _audio.PlayPvs(ReformSound, target);
            _popup.PopupEntity(Loc.GetString("clockwork-slab-hide-success", ("target", target)), target, actor);
            DeductCharge((slab.Owner, activeEnchant), 1, actor);
        }
    }

    #endregion
}
