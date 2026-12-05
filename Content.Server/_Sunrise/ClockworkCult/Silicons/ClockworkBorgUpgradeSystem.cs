using System.Linq;
using Content.Shared.Chat.TypingIndicator;
using Content.Shared._Sunrise.ClockworkCult.ItemEnchant;
using Content.Server._Sunrise.Silicons.Laws.Components;
using Content.Server.Chat.Managers;
using Content.Server.Roles;
using Content.Server.Silicons.Laws;
using Content.Server.Station.Systems;
using Content.Shared._Sunrise.ClockworkCult;
using Content.Shared._Sunrise.ClockworkCult.Components;
using Content.Shared._Sunrise.ClockworkCult.Systems;
using Content.Shared._Sunrise.Disguise;
using Content.Shared._Sunrise.ItemEnchant;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.Interaction;
using Content.Shared.Jittering;
using Content.Shared.Lock;
using Content.Shared.Mind;
using Content.Shared.Mind.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Movement.Components;
using Content.Shared.Movement.Systems;
using Content.Shared.NPC.Prototypes;
using Content.Shared.NPC.Systems;
using Content.Shared.Popups;
using Content.Shared.Roles;
using Content.Shared.Silicons.Borgs;
using Content.Shared.Silicons.Borgs.Components;
using Content.Shared.Silicons.Laws;
using Content.Shared.Silicons.Laws.Components;
using Content.Shared.Silicons.StationAi;
using Content.Shared.StatusEffectNew;
using Content.Shared.Storage;
using Content.Shared.Stunnable;
using Content.Shared.Tag;
using Content.Shared.Whitelist;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Wires;
using Robust.Server.Audio;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.Manager;

namespace Content.Server._Sunrise.ClockworkCult.Silicons;

/// <summary>
/// Серверная система обращения синтетиков в Заводной культ: улучшение киборгов, блокировка панели плитой,
/// сборка киборга из вместилища души, очистка при разборке/смерти и обращение киборгов и ИИ.
/// </summary>
public sealed partial class ClockworkBorgUpgradeSystem : EntitySystem
{
    [Dependency] private SharedMindSystem _mind = default!;
    [Dependency] private SharedRoleSystem _roles = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private AudioSystem _audio = default!;
    [Dependency] private NpcFactionSystem _faction = default!;
    [Dependency] private SiliconLawSystem _siliconLaw = default!;
    [Dependency] private MovementSpeedModifierSystem _movementSpeedModifier = default!;
    [Dependency] private SharedBorgSystem _borg = default!;
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private LockSystem _lock = default!;
    [Dependency] private SharedWiresSystem _wires = default!;
    [Dependency] private SharedStationAiSystem _stationAi = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private StatusEffectsSystem _statusEffects = default!;
    [Dependency] private SharedJitteringSystem _jittering = default!;
    [Dependency] private SharedTypingIndicatorSystem _typingIndicator = default!;
    [Dependency] private DisguiseSystem _disguise = default!;
    [Dependency] private StationSystem _station = default!;
    [Dependency] private IChatManager _chatMan = default!;
    [Dependency] private ClockworkCultistSystem _cultist = default!;
    [Dependency] private SharedStunSystem _stun = default!;
    [Dependency] private SharedUserInterfaceSystem _ui = default!;
    [Dependency] private ISerializationManager _serialization = default!;
    [Dependency] private SharedClockworkSiliconSystem _silicon = default!;

    [Dependency] private EntityQuery<ClockworkCultistComponent> _cultistQuery = default!;
    [Dependency] private EntityQuery<ClockworkBorgUpgradeComponent> _upgradeQuery = default!;
    [Dependency] private EntityQuery<ClockworkBorgComponent> _clockBorgQuery = default!;
    [Dependency] private EntityQuery<BorgSwitchableTypeComponent> _switchableTypeQuery = default!;
    [Dependency] private EntityQuery<CogscarabComponent> _scarabQuery = default!;
    [Dependency] private EntityQuery<ClockworkSlabComponent> _slabQuery = default!;
    [Dependency] private EntityQuery<ClockworkSoulVesselComponent> _vesselQuery = default!;
    [Dependency] private EntityQuery<EnchantableItemComponent> _enchantableQuery = default!;
    [Dependency] private EntityQuery<ActiveItemEnchantComponent> _activeEnchantQuery = default!;
    [Dependency] private EntityQuery<MovementSpeedModifierComponent> _speedQuery = default!;
    [Dependency] private EntityQuery<TransformComponent> _xformQuery = default!;
    [Dependency] private EntityQuery<BorgChassisComponent> _borgQuery = default!;
    [Dependency] private EntityQuery<StationAiCoreComponent> _aiCoreQuery = default!;
    [Dependency] private EntityQuery<SiliconLawProviderComponent> _lawProviderQuery = default!;
    [Dependency] private EntityQuery<LockComponent> _lockQuery = default!;
    [Dependency] private EntityQuery<WiresPanelComponent> _wiresPanelQuery = default!;
    [Dependency] private EntityQuery<ItemBorgModuleComponent> _itemModuleQuery = default!;
    [Dependency] private EntityQuery<BorgModuleComponent> _borgModuleQuery = default!;
    [Dependency] private EntityQuery<StorageComponent> _storageQuery = default!;
    [Dependency] private EntityQuery<ItemSlotsComponent> _itemSlotsQuery = default!;
    [Dependency] private EntityQuery<BallisticAmmoProviderComponent> _ballisticAmmoQuery = default!;
    [Dependency] private EntityQuery<BorgTransponderComponent> _transponderQuery = default!;
    [Dependency] private EntityQuery<BlockLawChangeComponent> _blockLawChangeQuery = default!;
    [Dependency] private EntityQuery<ActorComponent> _actorQuery = default!;



    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<BorgChassisComponent, InteractUsingEvent>(OnBorgInteractUsing);
        SubscribeLocalEvent<ClockworkCultistComponent, EntRemovedFromContainerMessage>(OnBorgBrainRemoved);
        SubscribeLocalEvent<ClockworkCultistComponent, EntGotInsertedIntoContainerMessage>(OnCultistGotInsertedIntoContainer);
        SubscribeLocalEvent<ClockworkConvertedAiCoreComponent, EntInsertedIntoContainerMessage>(OnConvertedAiCoreBrainInserted,
            after: [typeof(SharedStationAiSystem), typeof(SharedBorgSystem)]);
        SubscribeLocalEvent<ClockworkBorgComponent, EntInsertedIntoContainerMessage>(OnClockworkBorgBrainInserted,
            after: [typeof(SharedStationAiSystem), typeof(SharedBorgSystem)]);
        SubscribeLocalEvent<ClockworkBorgComponent, MindAddedMessage>(OnClockworkBorgMindAdded);
        SubscribeLocalEvent<ConvertSiliconToClockworkEvent>(OnConvertSilicon);
        SubscribeLocalEvent<SelectClockworkBorgTypeEvent>(OnSelectClockworkBorgType);
    }

    private void OnBorgInteractUsing(Entity<BorgChassisComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled)
            return;

        if (_upgradeQuery.HasComp(args.Used))
        {
            TryUpgradeBorg(ent, args.User, args.Used);
            args.Handled = true;
            return;
        }

        if (TryToggleBorgPanelLock(ent, args.User, args.Used))
        {
            args.Handled = true;
            return;
        }

        if (_vesselQuery.HasComp(args.Used) && !_scarabQuery.HasComp(ent.Owner))
        {
            TryInsertSoulVesselIntoBorg(ent, args.User, args.Used);
            // Всегда помечаем Handled, чтобы ванильный SharedBorgSystem.OnChassisInteractUsing не вставил сосуд в обход проверок.
            args.Handled = true;
        }
    }

    private void OnConvertSilicon(ConvertSiliconToClockworkEvent ev)
    {
        if (Deleted(ev.Target))
            return;

        if (_aiCoreQuery.TryGetComponent(ev.Target, out var aiCore))
        {
            ev.Success = ConvertStationAi((ev.Target, aiCore), ClockworkBorgPreset.Default.LawsetId);
            return;
        }

        if (_borgQuery.TryGetComponent(ev.Target, out var borg) && !_scarabQuery.HasComp(ev.Target))
        {
            ev.Success = ConvertBorgWeak((ev.Target, borg), ClockworkBorgPreset.Default.LawsetId, ev.StunBorg, ev.StunDuration);
        }
    }

    private void OnSelectClockworkBorgType(SelectClockworkBorgTypeEvent ev)
    {
        if (Deleted(ev.Borg)
            || !_borgQuery.TryGetComponent(ev.Borg, out var borg)
            || _scarabQuery.HasComp(ev.Borg)
            || !_cultistQuery.HasComp(ev.Borg)
            || !_switchableTypeQuery.TryGetComponent(ev.Borg, out var switchable)
            || switchable.SelectedBorgType != null)
        {
            return;
        }

        var preset = ClockworkBorgPreset.Default;
        if (!ConvertBorgFull((ev.Borg, borg), preset))
            return;

        _audio.PlayPvs(preset.UpgradeSound, ev.Borg);
        _popup.PopupEntity(Loc.GetString("clockwork-borg-upgraded"), ev.Borg, PopupType.Large);
    }

    #region Core Silicon Conversion

    /// <summary>
    /// Выполняет полную конвертацию шасси киборга в заводного служителя Ратвара (для ауры Ратвара и финальной волны).
    /// </summary>
    public bool TryConvertBorgFull(Entity<BorgChassisComponent> borg)
    {
        if (_scarabQuery.HasComp(borg.Owner) || _clockBorgQuery.HasComp(borg.Owner))
            return false;

        return ConvertBorgFull(borg, ClockworkBorgPreset.Default);
    }

    /// <summary>
    /// Переводит ядро станционного ИИ и всех связанных киборгов на законы Ратвара.
    /// </summary>
    public bool TryConvertStationAiToClockwork(Entity<StationAiCoreComponent> core)
    {
        return ConvertStationAi(core, ClockworkBorgPreset.Default.LawsetId);
    }

    private void ApplyClockworkSiliconConversion(
        EntityUid uid,
        ProtoId<SiliconLawsetPrototype> lawsetId,
        EntProtoId mindRolePrototype)
    {
        EnsureComp<ClockworkCultistComponent>(uid);

        if (_mind.TryGetMind(uid, out var mindId, out _) &&
            !_roles.MindHasRole<ClockworkCultistRoleComponent>(mindId))
        {
            _roles.MindAddRole(mindId, mindRolePrototype);
        }

        if (_lawProviderQuery.HasComp(uid))
        {
            var ratvarLaws = _siliconLaw.GetLawset(lawsetId);
            _siliconLaw.SetLaws(ratvarLaws.Laws, uid);
        }

        EnsureComp<BlockLawChangeComponent>(uid);
    }

    private bool ConvertBorgWeak(
        Entity<BorgChassisComponent> borg,
        ProtoId<SiliconLawsetPrototype> lawsetId,
        bool applyStun = false,
        TimeSpan? stunDuration = null)
    {
        if (_scarabQuery.HasComp(borg.Owner))
            return false;

        _ui.CloseUi(borg.Owner, BorgSwitchableTypeUiKey.SelectBorgType);

        ApplyClockworkSiliconConversion(borg.Owner, lawsetId, EnsureComp<ClockworkCultistComponent>(borg.Owner).MindRoleCultistPrototypeId);

        // Отвязываем киборга от не-культового ИИ / консоли робототехники.
        if (!HasCultistAiOnStation(borg.Owner) && _transponderQuery.HasComp(borg.Owner))
            RemComp<BorgTransponderComponent>(borg.Owner);

        if (applyStun && stunDuration is { } dur)
        {
            if (!_stun.TryAddParalyzeDuration(borg.Owner, dur))
                _stun.TryAddStunDuration(borg.Owner, dur);
        }

        return true;
    }

    private bool ConvertBorgFull(Entity<BorgChassisComponent> borg, ClockworkBorgPreset preset)
    {
        var borgUid = borg.Owner;
        var alreadyClocked = _clockBorgQuery.HasComp(borgUid);

        if (alreadyClocked
            ? !TryReplaceBorgBrain(borg, preset.SoulVesselPrototype)
            : !ReplaceBorgModules(borg, preset))
            return false;

        ApplyClockworkSiliconConversion(borgUid, preset.LawsetId, preset.MindRolePrototype);
        _silicon.ApplyBorgNightVision(borgUid, preset.NightVisionEffect);

        if (!HasCultistAiOnStation(borgUid) && _transponderQuery.HasComp(borgUid))
            RemComp<BorgTransponderComponent>(borgUid);

        _ui.CloseUi(borgUid, BorgSwitchableTypeUiKey.SelectBorgType);
        RemComp<BorgSwitchableTypeComponent>(borgUid);

        var clockBorg = EnsureComp<ClockworkBorgComponent>(borgUid);
        clockBorg.SpriteRsiPath = preset.SpriteRsiPath;
        clockBorg.BodyState = preset.BodyState;
        clockBorg.MovementState = preset.MovementState;
        Dirty(borgUid, clockBorg);
        _typingIndicator.SetIndicatorPrototype(borgUid, preset.TypingIndicator);

        EnsureComp<SpriteMovementComponent>(borgUid);

        if (!alreadyClocked)
        {
            if ((preset.WalkSpeedBonus != 0f || preset.SprintSpeedBonus != 0f) && _speedQuery.TryGetComponent(borgUid, out var speed))
            {
                _movementSpeedModifier.ChangeBaseSpeed(
                    borgUid,
                    speed.BaseWalkSpeed + preset.WalkSpeedBonus,
                    speed.BaseSprintSpeed + preset.SprintSpeedBonus,
                    speed.Acceleration,
                    speed);
            }
        }

        return true;
    }

    private bool ReplaceBorgModules(Entity<BorgChassisComponent> borg, ClockworkBorgPreset preset)
    {
        var oldModules = borg.Comp.ModuleContainer.ContainedEntities.ToArray();
        var newModules = new List<EntityUid>();
        var originals = new Dictionary<EntityUid, bool>();
        var storedItems = new Dictionary<EntityUid, Dictionary<string, EntityUid>>();
        var contents = new Dictionary<BaseContainer, EntityUid[]>();
        var selectedModule = borg.Comp.SelectedModule;
        var oldMax = borg.Comp.MaxModules;
        var oldWhitelist = borg.Comp.ModuleWhitelist;
        var destination = _transform.TryGetMapOrGridCoordinates(borg.Owner, out var coordinates) ? coordinates : (EntityCoordinates?) null;
        var committed = false;
        try
        {
            foreach (var prototype in preset.Modules)
            {
                var module = Spawn(prototype);
                newModules.Add(module);
                if (!_borgModuleQuery.HasComp(module) || !_container.CanInsert(module, borg.Comp.ModuleContainer, assumeEmpty: true))
                    return false;
            }

            _borg.UnselectModule(borg.AsNullable());
            foreach (var module in oldModules)
            {
                if (_borgModuleQuery.TryComp(module, out var comp))
                    originals[module] = comp.DefaultModule;
                if (!_itemModuleQuery.TryComp(module, out var itemModule) ||
                    !_container.TryGetContainer(module, itemModule.HoldingContainer, out var holding))
                    continue;
                storedItems[module] = new Dictionary<string, EntityUid>(itemModule.StoredItems);
                contents.TryAdd(holding, holding.ContainedEntities.ToArray());
                foreach (var tool in holding.ContainedEntities)
                {
                    if (_storageQuery.TryComp(tool, out var storage))
                        contents.TryAdd(storage.Container, storage.Container.ContainedEntities.ToArray());
                    if (_ballisticAmmoQuery.TryComp(tool, out var ammo))
                        contents.TryAdd(ammo.Container, ammo.Container.ContainedEntities.ToArray());
                    if (_itemSlotsQuery.TryComp(tool, out var slots))
                    {
                        foreach (var slot in slots.Slots.Values)
                        {
                            if (!slot.Locked && slot.ContainerSlot is { } container)
                                contents.TryAdd(container, container.ContainedEntities.ToArray());
                        }
                    }
                }
            }

            foreach (var module in oldModules)
            {
                if (_borgModuleQuery.TryComp(module, out var comp))
                    _borg.SetBorgModuleDefault((module, comp), false);
                _borg.UninstallModule(borg.AsNullable(), module);
                if (!_container.Remove(module, borg.Comp.ModuleContainer, force: true))
                    return false;
            }
            _borg.SetMaxModules(borg, preset.Modules.Count);
            _borg.SetModuleWhitelist(borg, new EntityWhitelist { Tags = [preset.ModuleTag] });
            foreach (var module in newModules)
            {
                _borg.InsertModule(borg, module);
                if (!borg.Comp.ModuleContainer.ContainedEntities.Contains(module) || TerminatingOrDeleted(module) ||
                    EntityManager.IsQueuedForDeletion(module) ||
                    (borg.Comp.Active && Comp<BorgModuleComponent>(module).InstalledEntity != borg.Owner))
                    return false;
            }

            foreach (var container in contents.Keys)
            {
                // Контейнер встроенных инструментов сохраняем до удаления старого модуля.
                if (oldModules.Contains(container.Owner))
                    continue;
                _container.EmptyContainer(container, force: true, destination: destination);
                if (container.ContainedEntities.Count != 0)
                    return false;
            }
            if (!TryReplaceBorgBrain(borg, preset.SoulVesselPrototype))
                return false;

            committed = true;
            foreach (var module in newModules)
                _borg.SetBorgModuleDefault((module, Comp<BorgModuleComponent>(module)), true);
            foreach (var module in oldModules)
                QueueDel(module);
            return true;
        }
        catch (Exception e)
        {
            Log.Error($"Failed to replace modules on {ToPrettyString(borg.Owner)}: {e}");
            return false;
        }
        finally
        {
            if (!committed)
            {
                foreach (var module in newModules)
                {
                    if (_borgModuleQuery.TryComp(module, out var comp))
                        _borg.SetBorgModuleDefault((module, comp), false);
                    if (borg.Comp.ModuleContainer.ContainedEntities.Contains(module))
                        _container.Remove(module, borg.Comp.ModuleContainer, force: true);
                    QueueDel(module);
                }
                _borg.SetMaxModules(borg, oldMax);
                _borg.SetModuleWhitelist(borg, oldWhitelist);
                foreach (var (container, items) in contents)
                {
                    foreach (var item in items)
                    {
                        if (!container.ContainedEntities.Contains(item) && !_container.Insert(item, container, force: true))
                            _borg.SetActive(borg, false);
                    }
                }
                foreach (var (module, items) in storedItems)
                {
                    if (_itemModuleQuery.TryComp(module, out var itemModule))
                        _borg.RestoreModuleItems((module, itemModule), items);
                }
                // Вставка в контейнер автоматически устанавливает модуль, поэтому сначала восстанавливаем инструменты.
                foreach (var module in oldModules)
                {
                    if (!borg.Comp.ModuleContainer.ContainedEntities.Contains(module) &&
                        !_container.Insert(module, borg.Comp.ModuleContainer, force: true))
                        _borg.SetActive(borg, false);
                    if (_borgModuleQuery.TryComp(module, out var comp) && originals.TryGetValue(module, out var original))
                        _borg.SetBorgModuleDefault((module, comp), original);
                }
                if (borg.Comp.Active)
                {
                    foreach (var module in oldModules)
                    {
                        if (_borgModuleQuery.TryComp(module, out var comp))
                            _borg.InstallModule(borg.AsNullable(), (module, comp));
                    }
                }
                if (selectedModule is { } selected && borg.Comp.Active)
                    _borg.SelectModule(borg.AsNullable(), selected);
            }
        }
    }

    #endregion
}
