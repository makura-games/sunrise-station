using Content.Shared._Sunrise.ItemEnchant;
using Content.Shared._Sunrise.ClockworkCult;
using Content.Shared._Sunrise.ClockworkCult.Components;
using Content.Shared._Sunrise.Disguise;
using Content.Shared._Sunrise.RadialSelector;
using Content.Shared.Bible.Components;
using Content.Shared.Body.Systems;
using Content.Shared.Cuffs;
using Content.Shared.Cuffs.Components;
using Content.Shared.Damage;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Damage.Systems;
using Content.Shared.DoAfter;
using Content.Shared.Doors.Components;
using Content.Shared.Doors.Systems;
using Content.Shared.Emp;
using Content.Shared.Examine;
using Content.Shared.FixedPoint;
using Content.Shared.Flash;
using Content.Shared.Humanoid;
using Content.Shared.Interaction;
using Content.Shared.Interaction.Events;
using Content.Shared.Item;
using Content.Shared.Jittering;
using Content.Shared.Lock;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Random.Helpers;
using Content.Shared.Silicons.Borgs.Components;
using Content.Shared.Silicons.StationAi;
using Content.Shared.Sound;
using Content.Shared.Sound.Components;
using Content.Shared.StatusEffectNew;
using Content.Shared.Storage.Components;
using Content.Shared.Storage.EntitySystems;
using Content.Shared.Stunnable;
using Content.Shared.Teleportation.Systems;
using Content.Shared.Timing.Components;
using Content.Shared.Tools.Components;
using Content.Shared.Wall;
using Content.Shared.Weapons.Melee;
using Robust.Shared.Audio;
using Robust.Shared.Containers;
using Robust.Shared.GameStates;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Shared._Sunrise.ClockworkCult.ItemEnchant;

/// <summary>
/// Модуль Заводной плиты <see cref="ClockworkItemEnchantSystem"/>: обрабатывает взаимодействия с плитой и 6 её чар
/// (оглушение, взлом, перековка стены, телепортация, лечение и маскировка структур/себя).
/// </summary>
public sealed partial class ClockworkItemEnchantSystem
{
    [Dependency] private SharedStunSystem _stun = default!;
    [Dependency] private StatusEffectsSystem _statusEffects = default!;
    [Dependency] private SharedEmpSystem _emp = default!;
    [Dependency] private SharedDoorSystem _door = default!;
    [Dependency] private LockSystem _lock = default!;
    [Dependency] private SharedEntityStorageSystem _entityStorage = default!;
    [Dependency] private SharedCuffableSystem _cuffable = default!;
    [Dependency] private DamageableSystem _damageable = default!;
    [Dependency] private BloodstreamSystem _bloodstream = default!;
    [Dependency] private DisguiseSystem _disguise = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private SharedStaminaSystem _stamina = default!;
    [Dependency] private SharedFlashSystem _flash = default!;
    [Dependency] private SharedJitteringSystem _jitter = default!;
    [Dependency] private ExamineSystemShared _examine = default!;
    [Dependency] private TeleportActionSystem _teleport = default!;
    [Dependency] private SharedContainerSystem _containers = default!;
    [Dependency] private SharedMapSystem _maps = default!;
    [Dependency] private IGameTiming _timing = default!;

    [Dependency] private EntityQuery<ClockworkSlabComponent> _slabQuery = default!;
    [Dependency] private EntityQuery<DoorComponent> _doorQuery = default!;
    [Dependency] private EntityQuery<DoorBoltComponent> _doorBoltQuery = default!;
    [Dependency] private EntityQuery<LockComponent> _lockQuery = default!;
    [Dependency] private EntityQuery<EntityStorageComponent> _storageQuery = default!;
    [Dependency] private EntityQuery<CuffableComponent> _cuffableQuery = default!;
    [Dependency] private EntityQuery<DisguisableComponent> _disguisableQuery = default!;
    [Dependency] private EntityQuery<MobStateComponent> _mobStateQuery = default!;
    [Dependency] private EntityQuery<HumanoidProfileComponent> _humanoidQuery = default!;
    [Dependency] private EntityQuery<BorgChassisComponent> _borgQuery = default!;
    [Dependency] private EntityQuery<StationAiCoreComponent> _aiCoreQuery = default!;
    [Dependency] private EntityQuery<ClockworkAltarComponent> _altarQuery = default!;
    [Dependency] private EntityQuery<BibleUserComponent> _bibleUserQuery = default!;
    [Dependency] private EntityQuery<DamageableComponent> _damageableQuery = default!;
    [Dependency] private EntityQuery<WallComponent> _wallQuery = default!;

    private const string WallReplacementMarkerName = "WallReplacementMarker";

    private static readonly Type[] PlushieDisguiseComponentTypes =
    [
        typeof(EmitSoundOnUseComponent),
        typeof(EmitSoundOnActivateComponent),
        typeof(EmitSoundOnCollideComponent),
        typeof(EmitSoundOnLandComponent),
        typeof(UseDelayComponent),
        typeof(MeleeWeaponComponent),
        typeof(SecretStashComponent),
        typeof(ToolOpenableComponent),
    ];

    private Type? _wallReplacementMarkerType;

    private void InitializeSlab()
    {
        if (_factory.TryGetRegistration(WallReplacementMarkerName, out var wallMarkerReg))
            _wallReplacementMarkerType = wallMarkerReg.Type;

        SubscribeLocalEvent<ClockworkSlabComponent, AfterInteractEvent>(OnSlabAfterInteract);
        SubscribeLocalEvent<ClockworkStructureComponent, InteractUsingEvent>(OnSlabStructureInteract,
            before: [typeof(Content.Shared.Construction.SharedConstructionSystem),
                typeof(Content.Shared.Construction.EntitySystems.AnchorableSystem)]);

        SubscribeLocalEvent<ClockworkSlabComponent, UseInHandEvent>(OnSlabUseInHand, before: new[] { typeof(SharedEmitSoundSystem) });
        SubscribeLocalEvent<ClockworkSlabComponent, DisguiseStateChangedEvent>(OnSlabDisguiseStateChanged);
        SubscribeLocalEvent<ToolOpenableComponent, ComponentStartup>(OnSlabToolOpenableStartup);
        SubscribeLocalEvent<DisguisableComponent, AfterAutoHandleStateEvent>(OnSlabDisguisableAfterState);

        SubscribeLocalEvent<ClockworkSlabComponent, ClockworkSlabTeleportDoAfterEvent>(OnSlabTeleportDoAfter);
        SubscribeLocalEvent<ClockworkSlabComponent, ClockworkSlabShortTeleportDoAfterEvent>(OnSlabShortTeleportDoAfter);

        SubscribeLocalEvent<ClockworkSlabComponent, RadialSelectorSelectedMessage>(OnSlabRadialSelected);
        SubscribeLocalEvent<ClockworkStructureComponent, ExaminedEvent>(OnClockworkStructureExamined);
    }

    #region Event Handlers

    private void OnSlabStructureInteract(Entity<ClockworkStructureComponent> structure, ref InteractUsingEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = TrySlabStructureInteract(structure.AsNullable(), args.Used, args.User, args.ClickLocation);
    }

    /// <summary>Применяет чары к структуре до штатного обработчика закрепления.</summary>
    public bool TrySlabStructureInteract(Entity<ClockworkStructureComponent?> structure, EntityUid used, EntityUid user, EntityCoordinates location)
    {
        if (!CanSlabStructureInteract(structure, used, user, location))
            return false;

        return DoSlabAfterInteract((used, _slabQuery.Comp(used)), user, structure.Owner, location);
    }

    /// <summary>Проверяет доступность чар без изменения структуры или плиты.</summary>
    public bool CanSlabStructureInteract(Entity<ClockworkStructureComponent?> structure, EntityUid used, EntityUid user, EntityCoordinates location, bool quiet = false)
    {
        return _clockworkStructureQuery.Resolve(structure, ref structure.Comp, false) &&
            _slabQuery.TryComp(used, out var slab) &&
            CanSlabAfterInteract((used, slab), user, structure.Owner, location, canReach: true, quiet: quiet);
    }

    private void OnClockworkStructureExamined(Entity<ClockworkStructureComponent> ent, ref ExaminedEvent args)
    {
        if (!_cultistQuery.HasComponent(args.Examiner))
            return;

        if (!_disguisableQuery.TryGetComponent(ent.Owner, out var disguisable) || disguisable.ActiveDisguise == null)
            return;

        var originalName = disguisable.OriginalName
            ?? (_metaQuery.TryGetComponent(ent.Owner, out var meta) ? meta.EntityPrototype?.Name : null)
            ?? string.Empty;

        args.PushMarkup(Loc.GetString("clockwork-structure-disguised-examined", ("name", originalName)));
    }

    private void OnSlabAfterInteract(Entity<ClockworkSlabComponent> slab, ref AfterInteractEvent args)
    {
        if (args.Handled)
            return;

        if (TrySlabAfterInteract((slab.Owner, slab.Comp), args.User, args.Target, args.ClickLocation, args.CanReach))
            args.Handled = true;
    }

    private void OnSlabUseInHand(Entity<ClockworkSlabComponent> slab, ref UseInHandEvent args)
    {
        if (args.Handled)
            return;

        if (TryUseSlabInHand((slab.Owner, slab.Comp), args.User))
            args.Handled = true;
    }

    private void OnSlabDisguiseStateChanged(Entity<ClockworkSlabComponent> slab, ref DisguiseStateChangedEvent args)
    {
        if (!_net.IsServer)
            return;

        if (args.Disguised)
        {
            if (!_disguise.TryGetActiveDisguise(slab.Owner, out var protoId)
                || !_proto.TryIndex<EntityPrototype>(protoId.Value, out var targetProto))
            {
                return;
            }

            if (targetProto.TryComp(out ItemComponent? protoItem, _factory)
                && TryComp<ItemComponent>(slab.Owner, out var slabItem))
            {
                slab.Comp.OriginalItemSize ??= slabItem.Size;
                _item.SetSize(slab.Owner, protoItem.Size, slabItem);
            }

            foreach (var compType in PlushieDisguiseComponentTypes)
            {
                if (!targetProto.Components.TryGetValue(_factory.GetComponentName(compType), out var protoEntry))
                    continue;

                if (TryComp(slab.Owner, compType, out var existingComp))
                {
                    if (existingComp is BaseEmitSoundComponent existingSound
                        && protoEntry.Component is BaseEmitSoundComponent protoSound)
                    {
                        slab.Comp.DisguiseSavedEmitSounds.TryAdd(compType, (existingSound.Sound, existingSound.Positional));
                        existingSound.Sound = protoSound.Sound;
                        existingSound.Positional = protoSound.Positional;
                        Dirty(slab.Owner, existingSound);
                    }

                    continue;
                }

                var instance = (Component)_factory.GetComponent(compType);
                var temp = (object)instance;
                _seriMan.CopyTo(protoEntry.Component, ref temp);
                var addedComp = (Component)temp!;
                AddComp(slab.Owner, addedComp, overwrite: true);
                Dirty(slab.Owner, addedComp);
                slab.Comp.DisguiseAddedComponents.Add(compType);
            }
        }
        else
        {
            if (TryComp<SecretStashComponent>(slab.Owner, out var stash)
                && stash.ItemContainer.ContainedEntity is { } stashed)
            {
                _containers.Remove(stashed, stash.ItemContainer, force: true);
            }

            foreach (var compType in slab.Comp.DisguiseAddedComponents)
            {
                RemComp(slab.Owner, compType);
            }

            slab.Comp.DisguiseAddedComponents.Clear();

            foreach (var (compType, savedSound) in slab.Comp.DisguiseSavedEmitSounds)
            {
                if (TryComp(slab.Owner, compType, out var existingComp)
                    && existingComp is BaseEmitSoundComponent existingSound)
                {
                    existingSound.Sound = savedSound.Sound;
                    existingSound.Positional = savedSound.Positional;
                    Dirty(slab.Owner, existingSound);
                }
            }

            slab.Comp.DisguiseSavedEmitSounds.Clear();

            if (slab.Comp.OriginalItemSize is { } origSize
                && TryComp<ItemComponent>(slab.Owner, out var slabItem))
            {
                _item.SetSize(slab.Owner, origSize, slabItem);
                slab.Comp.OriginalItemSize = null;
            }
        }
    }

    private void OnSlabToolOpenableStartup(Entity<ToolOpenableComponent> ent, ref ComponentStartup args)
    {
        if (_net.IsClient && _slabQuery.HasComp(ent.Owner))
            SyncClientToolOpenableFromDisguise(ent.Owner, ent.Comp);
    }

    private void OnSlabDisguisableAfterState(Entity<DisguisableComponent> ent, ref AfterAutoHandleStateEvent args)
    {
        if (_net.IsClient
            && _slabQuery.HasComp(ent.Owner)
            && TryComp<ToolOpenableComponent>(ent.Owner, out var toolOpenable))
        {
            SyncClientToolOpenableFromDisguise(ent.Owner, toolOpenable);
        }
    }

    /// <summary>
    /// Поля качества инструмента в ToolOpenableComponent не реплицируются, поэтому на клиенте восстанавливаем их
    /// из прототипа активной маскировки, чтобы глаголы контекстного меню совпадали с настоящей плюшкой.
    /// </summary>
    private void SyncClientToolOpenableFromDisguise(EntityUid uid, ToolOpenableComponent toolOpenable)
    {
        if (!_disguise.TryGetActiveDisguise(uid, out var protoId)
            || !_proto.TryIndex<EntityPrototype>(protoId.Value, out var targetProto)
            || !targetProto.TryComp<ToolOpenableComponent>(out var protoToolOpenable, _factory))
        {
            return;
        }

        toolOpenable.OpenToolQualityNeeded = protoToolOpenable.OpenToolQualityNeeded;
        toolOpenable.CloseToolQualityNeeded = protoToolOpenable.CloseToolQualityNeeded;
        toolOpenable.OpenTime = protoToolOpenable.OpenTime;
        toolOpenable.CloseTime = protoToolOpenable.CloseTime;
    }

    private void OnSlabTeleportDoAfter(Entity<ClockworkSlabComponent> slab, ref ClockworkSlabTeleportDoAfterEvent args)
    {
        StopTeleportChanneling(args.User);

        if (args.Cancelled || args.Handled
            || !_cultistQuery.HasComponent(args.User)
            || !IsItemAccessibleForEnchant(slab.Owner, args.User))
            return;

        if (!_activeEnchantQuery.TryGetComponent(slab.Owner, out var activeEnchant)
            || activeEnchant.EnchantId != slab.Comp.TeleportEnchant)
        {
            return;
        }

        var altar = GetEntity(args.Destination);
        if (!_altarQuery.HasComponent(altar)
            || !_xformQuery.TryGetComponent(altar, out var altarXform)
            || !altarXform.Anchored)
        {
            return;
        }

        if (!_net.IsServer)
        {
            args.Handled = true;
            return;
        }

        var destination = _transform.GetMoverCoordinates(altar);
        _transform.SetCoordinates(args.User, destination);
        _audio.PlayPvs(slab.Comp.TeleportSound, args.User);
        Spawn(slab.Comp.SparkEffectPrototype, destination);

        _popup.PopupEntity(Loc.GetString("clockwork-slab-teleport-success"), args.User, args.User);
        DeductCharge((slab.Owner, activeEnchant), 1, args.User);
        args.Handled = true;
    }

    private void OnSlabShortTeleportDoAfter(Entity<ClockworkSlabComponent> slab, ref ClockworkSlabShortTeleportDoAfterEvent args)
    {
        StopTeleportChanneling(args.User);

        if (args.Cancelled || args.Handled
            || !_cultistQuery.HasComponent(args.User)
            || !IsItemAccessibleForEnchant(slab.Owner, args.User))
            return;

        if (!_activeEnchantQuery.TryGetComponent(slab.Owner, out var activeEnchant)
            || activeEnchant.EnchantId != slab.Comp.TeleportEnchant)
        {
            return;
        }

        if (!_net.IsServer)
        {
            args.Handled = true;
            return;
        }

        var destination = GetCoordinates(args.Destination);
        if (!destination.IsValid(EntityManager))
        {
            args.Handled = true;
            return;
        }

        if (!CanStartShortTeleport(slab.AsNullable(), destination, args.User))
            return;
        _transform.SetCoordinates(args.User, destination);
        _audio.PlayPvs(slab.Comp.TeleportSound, args.User);
        Spawn(slab.Comp.SparkEffectPrototype, destination);

        _popup.PopupEntity(Loc.GetString("clockwork-slab-teleport-success"), args.User, args.User);
        DeductCharge((slab.Owner, activeEnchant), 1, args.User);
        args.Handled = true;
    }

    private void OnSlabRadialSelected(Entity<ClockworkSlabComponent> slab, ref RadialSelectorSelectedMessage args)
    {
        if (Equals(args.UiKey, ClockworkMagicUiKey.Disguise))
        {
            var parts = args.SelectedId.Split('|');
            if (parts.Length == 2 && NetEntity.TryParse(parts[0], out var netTarget))
                HandleDisguiseSelection(slab, args.Actor, netTarget, parts[1]);
        }
        else if (Equals(args.UiKey, ClockworkMagicUiKey.Teleport))
        {
            if (NetEntity.TryParse(args.SelectedId, out var altarNet))
                HandleTeleportSelection(slab, args.Actor, altarNet);
        }
    }

    #endregion

    #region Main Logic

    /// <summary>
    /// Проверяет, может ли культист применить активные чары плиты к цели в мире или тайлу.
    /// </summary>
    public bool CanSlabAfterInteract(
        Entity<ClockworkSlabComponent?> slab,
        EntityUid user,
        EntityUid? target,
        EntityCoordinates clickLocation,
        bool canReach,
        bool quiet = false)
    {
        if (!_slabQuery.Resolve(slab, ref slab.Comp, false))
            return false;

        // Замаскированная под плюшку плита не применяет чары.
        if (_disguise.IsDisguised(slab.Owner))
            return false;

        if (!_cultistQuery.HasComponent(user))
            return false;

        if (!_activeEnchantQuery.TryGetComponent(slab.Owner, out var activeEnchant))
            return false;

        // Короткий блинк до 7 тайлов работает на расстоянии и должен проверяться до CanReach.
        if (activeEnchant.EnchantId == slab.Comp.TeleportEnchant)
            return CanStartShortTeleport((slab.Owner, slab.Comp), clickLocation, user, quiet);

        if (!canReach || target is not { } targetUid)
            return false;

        if (activeEnchant.EnchantId == slab.Comp.StunEnchant)
            return CanSlabStun((slab.Owner, slab.Comp), targetUid);

        if (activeEnchant.EnchantId == slab.Comp.KnockEnchant)
            return CanSlabKnock((slab.Owner, slab.Comp), targetUid);

        if (activeEnchant.EnchantId == slab.Comp.HealEnchant)
            return CanSlabHeal((slab.Owner, slab.Comp), targetUid, user, quiet);

        if (activeEnchant.EnchantId == slab.Comp.HideEnchant)
            return CanSlabHide((slab.Owner, slab.Comp), targetUid);

        if (activeEnchant.EnchantId == slab.Comp.ReformEnchant)
            return CanSlabReform((slab.Owner, slab.Comp), targetUid, user, quiet);

        return false;
    }

    /// <summary>
    /// Пытается применить подготовленные чары плиты к <paramref name="target"/> или <paramref name="clickLocation"/>.
    /// </summary>
    public bool TrySlabAfterInteract(
        Entity<ClockworkSlabComponent?> slab,
        EntityUid user,
        EntityUid? target,
        EntityCoordinates clickLocation,
        bool canReach)
    {
        if (!_slabQuery.Resolve(slab, ref slab.Comp, false))
            return false;

        if (!CanSlabAfterInteract((slab.Owner, slab.Comp), user, target, clickLocation, canReach))
            return false;

        return DoSlabAfterInteract((slab.Owner, slab.Comp), user, target, clickLocation);
    }

    private bool DoSlabAfterInteract(
        Entity<ClockworkSlabComponent> slab,
        EntityUid user,
        EntityUid? target,
        EntityCoordinates clickLocation)
    {
        if (!_activeEnchantQuery.TryGetComponent(slab.Owner, out var activeEnchant))
            return false;

        if (activeEnchant.EnchantId == slab.Comp.TeleportEnchant)
            return DoStartShortTeleport(slab, clickLocation, user);

        if (target is not { } targetUid)
            return false;

        if (activeEnchant.EnchantId == slab.Comp.StunEnchant)
        {
            DoSlabStun(slab, activeEnchant, targetUid, user);
            return true;
        }

        if (activeEnchant.EnchantId == slab.Comp.KnockEnchant)
        {
            DoSlabKnock(slab, activeEnchant, targetUid, user);
            return true;
        }

        if (activeEnchant.EnchantId == slab.Comp.HealEnchant)
        {
            DoSlabHeal(slab, activeEnchant, targetUid, user);
            return true;
        }

        if (activeEnchant.EnchantId == slab.Comp.HideEnchant)
        {
            DoSlabHide(slab, targetUid, user);
            return true;
        }

        if (activeEnchant.EnchantId == slab.Comp.ReformEnchant)
            return DoSlabReform(slab, activeEnchant, targetUid, user);

        return false;
    }

    /// <summary>
    /// Проверяет, может ли <paramref name="user"/> использовать плиту в руке (раскрыть/обнять замаскированную, применить на себя или открыть меню).
    /// </summary>
    public bool CanUseSlabInHand(Entity<ClockworkSlabComponent?> slab, EntityUid user, bool quiet = false)
    {
        if (!_slabQuery.Resolve(slab, ref slab.Comp, false))
            return false;

        if (_disguise.IsDisguised(slab.Owner))
            return _cultistQuery.HasComponent(user);

        if (!_cultistQuery.HasComponent(user))
            return false;

        if (!_activeEnchantQuery.TryGetComponent(slab.Owner, out var activeEnchant))
            return _enchantableQuery.HasComponent(slab.Owner);

        if (activeEnchant.EnchantId == slab.Comp.TeleportEnchant)
            return CanOpenTeleportMenu((slab.Owner, slab.Comp), user, quiet);

        if (activeEnchant.EnchantId == slab.Comp.HealEnchant)
            return CanSlabHeal((slab.Owner, slab.Comp), user, user, quiet);

        if (activeEnchant.EnchantId == slab.Comp.HideEnchant)
            return CanSlabSelfHide((slab.Owner, slab.Comp));

        return _enchantableQuery.HasComponent(slab.Owner);
    }

    /// <summary>
    /// Обрабатывает активацию заводной плиты в руке с учётом маскировки и активных чар.
    /// </summary>
    public bool TryUseSlabInHand(Entity<ClockworkSlabComponent?> slab, EntityUid user)
    {
        if (!_slabQuery.Resolve(slab, ref slab.Comp, false))
            return false;

        if (!CanUseSlabInHand((slab.Owner, slab.Comp), user))
            return false;

        DoUseSlabInHand((slab.Owner, slab.Comp), user);
        return true;
    }

    private void DoUseSlabInHand(Entity<ClockworkSlabComponent> slab, EntityUid user)
    {
        if (_disguise.IsDisguised(slab.Owner))
        {
            if (_cultistQuery.HasComponent(user))
                _disguise.TryRevealDisguise(slab.Owner, user: user);

            return;
        }

        if (!_activeEnchantQuery.TryGetComponent(slab.Owner, out var activeEnchant))
        {
            if (_enchantableQuery.TryGetComponent(slab.Owner, out var enchantable))
                OpenEnchantSelectionMenu(slab.Owner, (slab.Owner, enchantable), user);
            return;
        }

        if (activeEnchant.EnchantId == slab.Comp.TeleportEnchant)
        {
            DoOpenTeleportMenu(slab, user);
        }
        else if (activeEnchant.EnchantId == slab.Comp.HealEnchant)
        {
            DoSlabHeal(slab, activeEnchant, user, user);
        }
        else if (activeEnchant.EnchantId == slab.Comp.HideEnchant)
        {
            DoSlabSelfHide(slab, activeEnchant, user);
        }
        else if (_enchantableQuery.TryGetComponent(slab.Owner, out var enchantable))
        {
            OpenEnchantSelectionMenu(slab.Owner, (slab.Owner, enchantable), user);
        }
    }

    #region Slab Stun

    /// <summary>
    /// Проверяет без изменения состояния, может ли чара оглушения подействовать на <paramref name="target"/>.
    /// </summary>
    public bool CanSlabStun(Entity<ClockworkSlabComponent?> slab, EntityUid target, bool quiet = false)
    {
        if (!_slabQuery.Resolve(slab, ref slab.Comp, false))
            return false;

        return _mobStateQuery.TryGetComponent(target, out var mobState)
            && !_mobState.IsDead(target, mobState)
            && !_cultistQuery.HasComponent(target);
    }

    /// <summary>
    /// Пытается поразить <paramref name="target"/> чарой оглушения плиты.
    /// </summary>
    public bool TrySlabStun(
        Entity<ClockworkSlabComponent?> slab,
        ActiveItemEnchantComponent activeEnchant,
        EntityUid target,
        EntityUid user)
    {
        if (!_slabQuery.Resolve(slab, ref slab.Comp, false))
            return false;

        if (!CanSlabStun((slab.Owner, slab.Comp), target))
            return false;

        DoSlabStun((slab.Owner, slab.Comp), activeEnchant, target, user);
        return true;
    }

    private void DoSlabStun(
        Entity<ClockworkSlabComponent> slab,
        ActiveItemEnchantComponent activeEnchant,
        EntityUid target,
        EntityUid user)
    {
        if (!_net.IsServer)
            return;

        if (_bibleUserQuery.HasComponent(target))
        {
            _popup.PopupEntity(Loc.GetString("clockwork-slab-stun-blocked"), target, user);
            DeductCharge((slab.Owner, activeEnchant), 1, user);
            return;
        }

        _stun.TryKnockdown(target, slab.Comp.StunKnockdownDuration, force: true);
        _stamina.TakeStaminaDamage(target, slab.Comp.StunStaminaDamage, source: user, with: slab.Owner);
        _flash.Flash(target, user, slab.Owner, slab.Comp.StunFlashDuration, 1f, displayPopup: false);

        if (_borgQuery.HasComponent(target))
        {
            var coords = _transform.GetMapCoordinates(target);
            _emp.EmpPulse(coords, slab.Comp.StunBorgEmpRange, slab.Comp.StunBorgEmpEnergy, slab.Comp.StunBorgEmpDuration, user);
            _expandingWave.SpawnEmpWave(coords, slab.Comp.StunBorgEmpRange);
        }
        else
        {
            _statusEffects.TryAddStatusEffectDuration(target, slab.Comp.MutedStatusEffect, slab.Comp.StunMuteDuration);
            _statusEffects.TryAddStatusEffectDuration(target, slab.Comp.StutterStatusEffect, slab.Comp.StunStutterDuration);
            _statusEffects.TryAddStatusEffectDuration(target, slab.Comp.RatvarianStatusEffect, slab.Comp.StunRatvarianDuration);
            _jitter.DoJitter(target, slab.Comp.StunJitterDuration, true);
        }

        _audio.PlayPvs(slab.Comp.ReformSound, target);
        _popup.PopupEntity(Loc.GetString("clockwork-slab-stun-success", ("target", target)), target, user);
        DeductCharge((slab.Owner, activeEnchant), 1, user);
    }

    #endregion

    #region Slab Knock

    /// <summary>
    /// Проверяет, может ли чара взлома разблокировать/открыть <paramref name="target"/> или снять наручники.
    /// </summary>
    public bool CanSlabKnock(Entity<ClockworkSlabComponent?> slab, EntityUid target, bool quiet = false)
    {
        if (!_slabQuery.Resolve(slab, ref slab.Comp, false))
            return false;

        var canOpenDoor = _doorQuery.TryGetComponent(target, out var door)
            && (door.State != DoorState.Open || (_doorBoltQuery.TryGetComponent(target, out var boltCheck) && boltCheck.BoltsDown));
        var canOpenStorage = _storageQuery.TryGetComponent(target, out var storage)
            && (!storage.Open || (_lockQuery.TryGetComponent(target, out var lockCheck) && lockCheck.Locked));
        var canUncuff = _cuffableQuery.TryGetComponent(target, out var cuffable)
            && _cuffable.TryGetLastCuff((target, cuffable), out _);

        return canOpenDoor || canOpenStorage || canUncuff;
    }

    /// <summary>
    /// Открывает закрытый/заболченный шлюз, отпирает хранилище или снимает наручники с <paramref name="target"/>.
    /// </summary>
    public bool TrySlabKnock(
        Entity<ClockworkSlabComponent?> slab,
        ActiveItemEnchantComponent activeEnchant,
        EntityUid target,
        EntityUid user)
    {
        if (!_slabQuery.Resolve(slab, ref slab.Comp, false))
            return false;

        if (!CanSlabKnock((slab.Owner, slab.Comp), target))
            return false;

        DoSlabKnock((slab.Owner, slab.Comp), activeEnchant, target, user);
        return true;
    }

    private void DoSlabKnock(
        Entity<ClockworkSlabComponent> slab,
        ActiveItemEnchantComponent activeEnchant,
        EntityUid target,
        EntityUid user)
    {
        if (!_net.IsServer)
            return;

        if (_doorQuery.TryGetComponent(target, out var door)
            && (door.State != DoorState.Open || (_doorBoltQuery.TryGetComponent(target, out var boltCheck) && boltCheck.BoltsDown)))
        {
            if (_doorBoltQuery.TryGetComponent(target, out var bolt))
                _door.SetBoltsDown((target, bolt), false, user);

            if (door.State == DoorState.Welded)
                _door.SetState(target, DoorState.Closed, door);

            _door.StartOpening(target, door, user);
        }
        else if (_storageQuery.TryGetComponent(target, out var storage)
                 && (!storage.Open || (_lockQuery.TryGetComponent(target, out var lockCheck) && lockCheck.Locked)))
        {
            if (_lockQuery.TryGetComponent(target, out var lockComp))
                _lock.Unlock(target, user, lockComp);

            _entityStorage.OpenStorage((target, storage), user);
        }
        else if (_cuffableQuery.TryGetComponent(target, out var cuffable)
                 && _cuffable.TryGetLastCuff((target, cuffable), out var cuff))
        {
            _cuffable.Uncuff(target, user, cuff.Value);
        }

        _audio.PlayPvs(slab.Comp.KnockSound, target);
        _popup.PopupEntity(Loc.GetString("clockwork-slab-knock-success", ("target", target)), target, user);
        DeductCharge((slab.Owner, activeEnchant), 1, user);
    }

    #endregion

    #region Slab Reform

    /// <summary>
    /// Проверяет, можно ли преобразовать <paramref name="target"/> в потайную латунную стену.
    /// </summary>
    public bool CanSlabReform(
        Entity<ClockworkSlabComponent?> slab,
        EntityUid target,
        EntityUid user,
        bool quiet = false)
    {
        if (!_slabQuery.Resolve(slab, ref slab.Comp, false))
            return false;

        if (!_wallQuery.HasComponent(target))
        {
            if (!quiet && _net.IsServer)
                _popup.PopupEntity(Loc.GetString("clockwork-slab-reform-invalid-target"), target, user);
            return false;
        }

        // Маркер WallReplacementMarkerComponent существует только на сервере, поэтому на клиенте пропускаем детальный отсев стен.
        if (!_net.IsServer)
            return true;

        if (!IsReformableWall(slab.Comp, target))
        {
            if (!quiet)
                _popup.PopupEntity(Loc.GetString("clockwork-slab-reform-invalid-target"), target, user);
            return false;
        }

        return true;
    }

    /// <summary>
    /// Мгновенно преобразует <paramref name="target"/> в потайную латунную стену.
    /// </summary>
    public bool TrySlabReform(Entity<ClockworkSlabComponent?> slab, EntityUid target, EntityUid user)
    {
        if (!_slabQuery.Resolve(slab, ref slab.Comp, false))
            return false;

        if (!_activeEnchantQuery.TryGetComponent(slab.Owner, out var activeEnchant)
            || activeEnchant.EnchantId != slab.Comp.ReformEnchant)
        {
            return false;
        }

        if (!CanSlabReform((slab.Owner, slab.Comp), target, user))
            return false;

        return DoSlabReform((slab.Owner, slab.Comp), activeEnchant, target, user);
    }

    private bool DoSlabReform(
        Entity<ClockworkSlabComponent> slab,
        ActiveItemEnchantComponent activeEnchant,
        EntityUid target,
        EntityUid user)
    {
        if (!_net.IsServer)
            return true;

        if (TerminatingOrDeleted(target) || EntityManager.IsQueuedForDeletion(target) || !IsReformableWall(slab.Comp, target))
            return false;

        var wallXform = _xformQuery.GetComponent(target);
        var spawnCoords = wallXform.Coordinates;
        var wallRotation = GetFalseWallRotation(target, wallXform);

        QueueDel(target);
        var falseWall = Spawn(slab.Comp.FalseWallPrototype, spawnCoords);
        _transform.SetLocalRotation(falseWall, wallRotation);
        _audio.PlayPvs(slab.Comp.ReformSound, falseWall);

        DeductCharge((slab.Owner, activeEnchant), 1, user);
        return true;
    }

    #endregion

    #region Slab Teleport

    /// <summary>
    /// Проверяет, есть ли хотя бы один закреплённый алтарь, доступный для телепортации.
    /// </summary>
    public bool CanOpenTeleportMenu(Entity<ClockworkSlabComponent?> slab, EntityUid user, bool quiet = false)
    {
        if (!_slabQuery.Resolve(slab, ref slab.Comp, false))
            return false;

        // На клиенте список структур ограничен PVS, поэтому наличие алтарей проверяет сервер.
        if (!_net.IsServer)
            return true;

        var query = EntityQueryEnumerator<ClockworkAltarComponent, TransformComponent>();
        while (query.MoveNext(out var altarUid, out _, out var xform))
        {
            if (xform.Anchored)
                return true;
        }

        if (!quiet)
            _popup.PopupEntity(Loc.GetString("clockwork-slab-teleport-no-altars"), slab.Owner, user);

        return false;
    }

    /// <summary>
    /// Открывает радиальное меню выбора закреплённых алтарей для дальней телепортации.
    /// </summary>
    public bool TryOpenTeleportMenu(Entity<ClockworkSlabComponent?> slab, EntityUid user)
    {
        if (!_slabQuery.Resolve(slab, ref slab.Comp, false))
            return false;

        if (!CanOpenTeleportMenu((slab.Owner, slab.Comp), user))
            return false;

        DoOpenTeleportMenu((slab.Owner, slab.Comp), user);
        return true;
    }

    private void DoOpenTeleportMenu(Entity<ClockworkSlabComponent> slab, EntityUid user)
    {
        if (!_net.IsServer)
            return;

        var query = EntityQueryEnumerator<ClockworkAltarComponent, TransformComponent, MetaDataComponent>();
        var altars = new List<(NetEntity Net, string Name, string? PrototypeId)>();

        while (query.MoveNext(out var altarUid, out _, out var xform, out var meta))
        {
            if (!xform.Anchored)
                continue;

            var locEv = new GetClockworkAltarLocationEvent(altarUid);
            RaiseLocalEvent(ref locEv);
            var displayName = !string.IsNullOrEmpty(locEv.Location)
                ? locEv.Location
                : (_disguisableQuery.TryGetComponent(altarUid, out var disguisable)
                    && disguisable.ActiveDisguise != null
                    && !string.IsNullOrEmpty(disguisable.OriginalName)
                    ? disguisable.OriginalName
                    : meta.EntityName);

            altars.Add((GetNetEntity(altarUid), displayName, meta.EntityPrototype?.ID));
        }

        if (altars.Count == 0)
            return;

        altars.Sort(static (a, b) => a.Net.Id.CompareTo(b.Net.Id));

        var entries = new List<RadialSelectorEntry>(altars.Count);
        var nameCounts = new Dictionary<string, int>();

        foreach (var (netEnt, baseName, protoId) in altars)
        {
            nameCounts.TryGetValue(baseName, out var count);
            count++;
            nameCounts[baseName] = count;

            var label = count > 1 ? $"{baseName} #{count}" : baseName;
            entries.Add(new RadialSelectorEntry(
                Id: netEnt.ToString(),
                Text: label,
                PrototypeId: protoId));
        }

        _ui.OpenUi(slab.Owner, ClockworkMagicUiKey.Teleport, user);
        _selector.SetPersonalEntries(slab.Owner, user, entries, ClockworkMagicUiKey.Teleport);
    }

    /// <summary>
    /// Проверяет дистанцию, линию видимости и проходимость цели перед коротким блинком плитой.
    /// </summary>
    public bool CanStartShortTeleport(
        Entity<ClockworkSlabComponent?> slab,
        EntityCoordinates targetCoords,
        EntityUid user,
        bool quiet = false)
    {
        if (!_slabQuery.Resolve(slab, ref slab.Comp, false))
            return false;

        if (!_cultistQuery.HasComponent(user)
            || !IsItemAccessibleForEnchant(slab.Owner, user)
            || !targetCoords.IsValid(EntityManager))
            return false;

        var userCoords = _transform.GetMoverCoordinates(user);
        if (!userCoords.TryDistance(EntityManager, _transform, targetCoords, out var distance))
            return false;

        if (distance > slab.Comp.BlinkMaxRange)
        {
            if (!quiet && _net.IsServer)
                _popup.PopupEntity(Loc.GetString("clockwork-slab-teleport-too-far"), user, user);
            return false;
        }

        if (distance < slab.Comp.BlinkMinRange)
        {
            if (!quiet && _net.IsServer)
                _popup.PopupEntity(Loc.GetString("clockwork-slab-teleport-too-close"), user, user);
            return false;
        }

        if (!_examine.InRangeUnOccluded(user, targetCoords, range: slab.Comp.BlinkMaxRange))
        {
            if (!quiet && _net.IsServer)
                _popup.PopupEntity(Loc.GetString("clockwork-slab-teleport-blocked"), user, user);
            return false;
        }

        var targetMapCoords = _transform.ToMapCoordinates(targetCoords);
        var targetRot = _xformQuery.TryGetComponent(targetCoords.EntityId, out var targetXform)
            ? _transform.GetWorldRotation(targetXform)
            : Angle.Zero;

        if (_teleport.IsDestinationBlocked(user, targetMapCoords, targetRot))
        {
            if (!quiet && _net.IsServer)
                _popup.PopupEntity(Loc.GetString("clockwork-slab-teleport-blocked"), user, user);
            return false;
        }

        return true;
    }

    /// <summary>
    /// Запускает DoAfter короткого блинка в точку <paramref name="targetCoords"/>.
    /// </summary>
    public bool TryStartShortTeleport(Entity<ClockworkSlabComponent?> slab, EntityCoordinates targetCoords, EntityUid user)
    {
        if (!_slabQuery.Resolve(slab, ref slab.Comp, false))
            return false;

        if (!CanStartShortTeleport((slab.Owner, slab.Comp), targetCoords, user))
            return false;

        return DoStartShortTeleport((slab.Owner, slab.Comp), targetCoords, user);
    }

    private bool DoStartShortTeleport(Entity<ClockworkSlabComponent> slab, EntityCoordinates targetCoords, EntityUid user)
    {
        var ev = new ClockworkSlabShortTeleportDoAfterEvent(GetNetCoordinates(targetCoords));
        var doAfterArgs = new DoAfterArgs(EntityManager, user, slab.Comp.TeleportDoAfterDelay, ev, slab.Owner, target: slab.Owner, used: slab.Owner)
        {
            BreakOnMove = true,
            BreakOnDamage = true,
            NeedHand = true,
        };

        if (!_doAfter.TryStartDoAfter(doAfterArgs))
            return false;

        StartTeleportChanneling(user, slab.Comp.TeleportDoAfterDelay);
        if (_net.IsServer)
            _popup.PopupEntity(Loc.GetString("clockwork-slab-teleport-channeling"), user, user);
        return true;
    }

    #endregion

    #region Slab Heal

    /// <summary>
    /// Проверяет, можно ли исцелить раны цели <paramref name="target"/> заводной плитой.
    /// </summary>
    public bool CanSlabHeal(
        Entity<ClockworkSlabComponent?> slab,
        EntityUid target,
        EntityUid user,
        bool quiet = false)
    {
        if (!_slabQuery.Resolve(slab, ref slab.Comp, false))
            return false;

        if (!_mobStateQuery.TryGetComponent(target, out var mobState) || _mobState.IsDead(target, mobState))
            return false;

        if (!_cultistQuery.HasComponent(target))
        {
            if (!quiet && _net.IsServer)
                _popup.PopupEntity(Loc.GetString("clockwork-slab-heal-fail-noncult"), target, user);
            return false;
        }

        if (_borgQuery.HasComponent(target) || _aiCoreQuery.HasComponent(target))
        {
            if (!quiet && _net.IsServer)
                _popup.PopupEntity(Loc.GetString("clockwork-slab-heal-fail-silicon"), target, user);
            return false;
        }

        if (_damageableQuery.TryGetComponent(target, out var damageable) &&
            _damageable.GetPositiveDamage((target, damageable)).Empty)
        {
            if (!quiet && _net.IsServer)
                _popup.PopupEntity(Loc.GetString("clockwork-slab-heal-fail-full"), target, user);
            return false;
        }

        return true;
    }

    /// <summary>
    /// Исцеляет раны <paramref name="target"/> и списывает один заряд с плиты.
    /// </summary>
    public bool TrySlabHeal(
        Entity<ClockworkSlabComponent?> slab,
        ActiveItemEnchantComponent activeEnchant,
        EntityUid target,
        EntityUid user)
    {
        if (!_slabQuery.Resolve(slab, ref slab.Comp, false))
            return false;

        if (!CanSlabHeal((slab.Owner, slab.Comp), target, user))
            return false;

        DoSlabHeal((slab.Owner, slab.Comp), activeEnchant, target, user);
        return true;
    }

    private void DoSlabHeal(
        Entity<ClockworkSlabComponent> slab,
        ActiveItemEnchantComponent activeEnchant,
        EntityUid target,
        EntityUid user)
    {
        if (!_net.IsServer)
            return;

        if (_humanoidQuery.HasComponent(target))
        {
            HealUpTo(target, slab.Comp.HumanoidBruteHeal, user, BruteDamageTypes);
            HealUpTo(target, slab.Comp.HumanoidBurnHeal, user, BurnDamageTypes);
        }
        else
        {
            HealUpTo(target, slab.Comp.ConstructHeal, user);
        }

        if (_bloodstreamQuery.TryGetComponent(target, out var bloodstream))
            _bloodstream.TryModifyBleedAmount((target, bloodstream), -bloodstream.BleedAmount);

        _audio.PlayPvs(slab.Comp.ReformSound, target);
        _popup.PopupEntity(Loc.GetString("clockwork-slab-heal-success", ("target", target)), target, user);

        DeductCharge((slab.Owner, activeEnchant), 1, user);
    }

    #endregion

    #region Slab Hide

    /// <summary>
    /// Проверяет, поддерживает ли <paramref name="target"/> маскировку с помощью чары скрытия плиты.
    /// </summary>
    public bool CanSlabHide(Entity<ClockworkSlabComponent?> slab, EntityUid target, bool quiet = false)
    {
        if (!_slabQuery.Resolve(slab, ref slab.Comp, false))
            return false;

        if (target == slab.Owner)
            return false;

        return _disguisableQuery.TryGetComponent(target, out var disguisable)
            && disguisable.DisguisePrototypes.Count > 0;
    }

    /// <summary>
    /// Открывает радиальное меню выбора маскировки для цели <paramref name="target"/>.
    /// </summary>
    public bool TrySlabHide(Entity<ClockworkSlabComponent?> slab, EntityUid target, EntityUid user)
    {
        if (!_slabQuery.Resolve(slab, ref slab.Comp, false))
            return false;

        if (!CanSlabHide((slab.Owner, slab.Comp), target))
            return false;

        DoSlabHide((slab.Owner, slab.Comp), target, user);
        return true;
    }

    private void DoSlabHide(Entity<ClockworkSlabComponent> slab, EntityUid target, EntityUid user)
    {
        if (!_net.IsServer || !_disguisableQuery.TryGetComponent(target, out var disguisable))
            return;

        var entries = new List<RadialSelectorEntry>(disguisable.DisguisePrototypes.Count);
        foreach (var protoId in disguisable.DisguisePrototypes)
        {
            var name = _proto.TryIndex<EntityPrototype>(protoId, out var proto) ? proto.Name : protoId.Id;
            entries.Add(new RadialSelectorEntry(
                Id: $"{GetNetEntity(target)}|{protoId.Id}",
                Text: name,
                PrototypeId: protoId.Id));
        }

        _ui.OpenUi(slab.Owner, ClockworkMagicUiKey.Disguise, user);
        _selector.SetPersonalEntries(slab.Owner, user, entries, ClockworkMagicUiKey.Disguise);
    }

    /// <summary>
    /// Проверяет, может ли <paramref name="slab"/> замаскироваться под плюшевую игрушку в руке.
    /// </summary>
    public bool CanSlabSelfHide(Entity<ClockworkSlabComponent?> slab, bool quiet = false)
    {
        if (!_slabQuery.Resolve(slab, ref slab.Comp, false))
            return false;

        return _disguisableQuery.TryGetComponent(slab.Owner, out var disguisable)
            && disguisable.DisguisePrototypes.Count > 0;
    }

    /// <summary>
    /// Маскирует заводную плиту под случайную плюшевую игрушку и списывает один заряд.
    /// </summary>
    public bool TrySlabSelfHide(
        Entity<ClockworkSlabComponent?> slab,
        ActiveItemEnchantComponent activeEnchant,
        EntityUid user)
    {
        if (!_slabQuery.Resolve(slab, ref slab.Comp, false))
            return false;

        if (!CanSlabSelfHide((slab.Owner, slab.Comp)))
            return false;

        DoSlabSelfHide((slab.Owner, slab.Comp), activeEnchant, user);
        return true;
    }

    private void DoSlabSelfHide(
        Entity<ClockworkSlabComponent> slab,
        ActiveItemEnchantComponent activeEnchant,
        EntityUid user)
    {
        if (!_net.IsServer || !_disguisableQuery.TryGetComponent(slab.Owner, out var disguisable))
            return;

        var rand = SharedRandomExtensions.PredictedRandom(_timing, GetNetEntity(slab.Owner), GetNetEntity(user));
        var chosen = disguisable.DisguisePrototypes[rand.Next(disguisable.DisguisePrototypes.Count)];
        if (!_disguise.TryDisguise((slab.Owner, disguisable), chosen))
            return;

        _audio.PlayPvs(slab.Comp.ReformSound, user);
        _popup.PopupEntity(Loc.GetString("clockwork-slab-hide-self-success"), slab.Owner, user);
        DeductCharge((slab.Owner, activeEnchant), 1, user);
    }

    #endregion

    #endregion

    #region Helpers

    private Angle GetFalseWallRotation(EntityUid targetWall, TransformComponent wallXform)
    {
        if (wallXform.GridUid is not { } gridUid || !TryComp<MapGridComponent>(gridUid, out var grid))
            return wallXform.LocalRotation;

        var tile = _maps.CoordinatesToTile(gridUid, grid, wallXform.Coordinates);
        var hasHorizontal = HasWallOnTile(gridUid, grid, tile + new Vector2i(1, 0), targetWall)
            || HasWallOnTile(gridUid, grid, tile + new Vector2i(-1, 0), targetWall);
        var hasVertical = HasWallOnTile(gridUid, grid, tile + new Vector2i(0, 1), targetWall)
            || HasWallOnTile(gridUid, grid, tile + new Vector2i(0, -1), targetWall);

        if (hasHorizontal && !hasVertical)
            return Angle.Zero;

        if (hasVertical && !hasHorizontal)
            return Angle.FromDegrees(90);

        return wallXform.LocalRotation;
    }

    private bool HasWallOnTile(EntityUid gridUid, MapGridComponent grid, Vector2i tile, EntityUid ignoreWall)
    {
        foreach (var ent in _maps.GetAnchoredEntities(gridUid, grid, tile))
        {
            if (ent == ignoreWall)
                continue;

            if (_wallQuery.HasComponent(ent))
                return true;
        }

        return false;
    }

    private bool IsReformableWall(ClockworkSlabComponent comp, EntityUid target)
    {
        if (_wallReplacementMarkerType != null && HasComp(target, _wallReplacementMarkerType))
            return true;

        if (comp.ReformableWallPrototypes.Count > 0
            && _metaQuery.TryGetComponent(target, out var meta)
            && meta.EntityPrototype != null
            && comp.ReformableWallPrototypes.Contains(meta.EntityPrototype.ID))
        {
            return true;
        }

        return false;
    }

    private void StartTeleportChanneling(EntityUid user, TimeSpan duration)
    {
        if (!_net.IsServer)
            return;

        var comp = EnsureComp<ClockworkTeleportChannelingComponent>(user);
        comp.StartTime = _timing.CurTime;
        comp.Duration = duration;
        Dirty(user, comp);
    }

    private void StopTeleportChanneling(EntityUid user)
    {
        if (_net.IsServer)
            RemComp<ClockworkTeleportChannelingComponent>(user);
    }

    private void HandleTeleportSelection(Entity<ClockworkSlabComponent> slab, EntityUid actor, NetEntity altarNet)
    {
        _ui.CloseUi(slab.Owner, ClockworkMagicUiKey.Teleport, actor);

        if (!_net.IsServer || !_cultistQuery.HasComponent(actor))
            return;

        if (!_activeEnchantQuery.TryGetComponent(slab.Owner, out var activeEnchant)
            || activeEnchant.EnchantId != slab.Comp.TeleportEnchant)
        {
            return;
        }

        var altar = GetEntity(altarNet);
        if (!_altarQuery.HasComponent(altar)
            || !_xformQuery.TryGetComponent(altar, out var altarXform)
            || !altarXform.Anchored)
        {
            return;
        }

        var ev = new ClockworkSlabTeleportDoAfterEvent(altarNet);
        var doAfterArgs = new DoAfterArgs(EntityManager, actor, slab.Comp.TeleportDoAfterDelay, ev, slab.Owner, target: slab.Owner, used: slab.Owner)
        {
            BreakOnMove = true,
            BreakOnDamage = true,
            NeedHand = true,
        };

        if (!_doAfter.TryStartDoAfter(doAfterArgs))
            return;

        StartTeleportChanneling(actor, slab.Comp.TeleportDoAfterDelay);
        _popup.PopupEntity(Loc.GetString("clockwork-slab-teleport-channeling"), actor, actor);
    }

    private void HandleDisguiseSelection(Entity<ClockworkSlabComponent> slab, EntityUid actor, NetEntity netTarget, string prototypeId)
    {
        _ui.CloseUi(slab.Owner, ClockworkMagicUiKey.Disguise, actor);

        if (!_net.IsServer || !_cultistQuery.HasComponent(actor))
            return;

        if (!_activeEnchantQuery.TryGetComponent(slab.Owner, out var activeEnchant)
            || activeEnchant.EnchantId != slab.Comp.HideEnchant)
        {
            return;
        }

        var target = GetEntity(netTarget);
        if (target == slab.Owner || !_disguisableQuery.TryGetComponent(target, out var disguisable))
            return;

        if (!_interaction.InRangeUnobstructed(actor, target))
            return;

        if (_disguise.TryDisguise((target, disguisable), prototypeId))
        {
            _audio.PlayPvs(slab.Comp.ReformSound, target);
            _popup.PopupEntity(Loc.GetString("clockwork-slab-hide-success", ("target", target)), target, actor);
            DeductCharge((slab.Owner, activeEnchant), 1, actor);
        }
    }

    private static readonly IReadOnlyList<ProtoId<DamageTypePrototype>> BruteDamageTypes = ClockworkDamageTypes.Brute;
    private static readonly IReadOnlyList<ProtoId<DamageTypePrototype>> BurnDamageTypes = ClockworkDamageTypes.SlabBurn;

    private void HealUpTo(
        EntityUid target,
        float amount,
        EntityUid? user,
        IReadOnlyList<ProtoId<DamageTypePrototype>>? damageTypes = null)
    {
        if (!_damageableQuery.TryGetComponent(target, out var damageable))
            return;

        var positive = _damageable.GetPositiveDamage((target, damageable));

        var remaining = FixedPoint2.New(amount);
        if (remaining <= FixedPoint2.Zero || positive.Empty)
            return;

        var healSpec = new DamageSpecifier();
        foreach (var (type, current) in positive.DamageDict)
        {
            if (remaining <= FixedPoint2.Zero)
                break;

            if (damageTypes != null && !ContainsDamageType(damageTypes, type))
                continue;

            var take = FixedPoint2.Min(current, remaining);
            healSpec.DamageDict[type] = -take;
            remaining -= take;
        }

        if (!healSpec.Empty)
        {
            _damageable.TryChangeDamage(
                target,
                healSpec,
                ignoreResistances: true,
                interruptsDoAfters: false,
                origin: user,
                ignoreGlobalModifiers: true,
                ignoreVariance: true);
        }
    }

    private static bool ContainsDamageType(IReadOnlyList<ProtoId<DamageTypePrototype>> types, string targetType)
    {
        for (var i = 0; i < types.Count; i++)
        {
            if (types[i].Id == targetType)
                return true;
        }

        return false;
    }

    #endregion
}
