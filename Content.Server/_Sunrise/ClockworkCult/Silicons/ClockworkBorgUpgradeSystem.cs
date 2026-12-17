using System.Linq;
using Content.Shared.Chat.TypingIndicator;
using Content.Shared._Sunrise.ClockworkCult.ItemEnchant;
using Content.Server._Sunrise.Silicons.Laws.Components;
using Content.Server.Chat.Managers;
using Content.Server.Roles;
using Content.Server.Silicons.Laws;
using Content.Server._Sunrise.Silicons;
using Content.Shared._Sunrise.ClockworkCult;
using Content.Shared._Sunrise.ClockworkCult.Components;
using Content.Shared._Sunrise.ClockworkCult.Systems;
using Content.Shared._Sunrise.Disguise;
using Content.Shared._Sunrise.ItemEnchant;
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
using Content.Shared.Stunnable;
using Content.Shared.Tag;
using Content.Shared.Whitelist;
using Content.Shared.Wires;
using Robust.Server.Audio;
using Robust.Shared.Containers;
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
    [Dependency] private BorgModuleReplacementSystem _modules = default!;
    [Dependency] private LockSystem _lock = default!;
    [Dependency] private SharedWiresSystem _wires = default!;
    [Dependency] private SharedStationAiSystem _stationAi = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private StatusEffectsSystem _statusEffects = default!;
    [Dependency] private SharedJitteringSystem _jittering = default!;
    [Dependency] private SharedTypingIndicatorSystem _typingIndicator = default!;
    [Dependency] private DisguiseSystem _disguise = default!;
    [Dependency] private StationAiBorgParentSystem _parents = default!;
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
    [Dependency] private EntityQuery<BorgChassisComponent> _borgQuery = default!;
    [Dependency] private EntityQuery<StationAiCoreComponent> _aiCoreQuery = default!;
    [Dependency] private EntityQuery<ClockworkConvertedAiCoreComponent> _convertedAiCoreQuery = default!;
    [Dependency] private EntityQuery<SiliconLawProviderComponent> _lawProviderQuery = default!;
    [Dependency] private EntityQuery<LockComponent> _lockQuery = default!;
    [Dependency] private EntityQuery<WiresPanelComponent> _wiresPanelQuery = default!;
    [Dependency] private EntityQuery<BorgTransponderComponent> _transponderQuery = default!;
    [Dependency] private EntityQuery<BlockLawChangeComponent> _blockLawChangeQuery = default!;
    [Dependency] private EntityQuery<ActorComponent> _actorQuery = default!;



    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<BorgChassisComponent, InteractUsingEvent>(OnBorgInteractUsing);
        SubscribeLocalEvent<ClockworkCultistComponent, EntRemovedFromContainerMessage>(OnBorgBrainRemoved);
        SubscribeLocalEvent<ClockworkCultistComponent, EntGotInsertedIntoContainerMessage>(OnCultistGotInsertedIntoContainer);
        SubscribeLocalEvent<ClockworkPendingAiCoreComponent, EntInsertedIntoContainerMessage>(OnPendingAiCoreBrainInserted,
            after: [typeof(SharedStationAiSystem), typeof(SharedBorgSystem)]);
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
            args.Handled = true;
        }
    }

    private void OnConvertSilicon(ConvertSiliconToClockworkEvent ev)
    {
        if (Deleted(ev.Target))
            return;

        if (_aiCoreQuery.TryGetComponent(ev.Target, out var aiCore))
        {
            ev.Success = ConvertStationAi((ev.Target, aiCore), ClockworkBorgPreset.Default.LawsetId, reward: true);
            return;
        }

        if (_borgQuery.TryGetComponent(ev.Target, out var borg) && !_scarabQuery.HasComp(ev.Target))
        {
            ev.Success = ConvertBorgWeak((ev.Target, borg), ClockworkBorgPreset.Default.LawsetId, ev.StunBorg, ev.StunDuration, reward: true);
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
        EntProtoId mindRolePrototype,
        bool reward = false)
    {
        EnsureComp<ClockworkCultistComponent>(uid);

        if (_mind.TryGetMind(uid, out var mindId, out _) &&
            !_roles.MindHasRole<ClockworkCultistRoleComponent>(mindId))
        {
            _roles.MindAddRole(mindId, mindRolePrototype);
            if (reward)
                _cultist.RewardConversion(mindId);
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
        TimeSpan? stunDuration = null,
        bool reward = false)
    {
        if (_scarabQuery.HasComp(borg.Owner))
            return false;

        _ui.CloseUi(borg.Owner, BorgSwitchableTypeUiKey.SelectBorgType);

        var firstConversion = !_cultistQuery.HasComp(borg.Owner);
        var cultist = EnsureComp<ClockworkCultistComponent>(borg.Owner);
        ApplyClockworkSiliconConversion(borg.Owner, lawsetId, cultist.MindRoleCultistPrototypeId, reward && firstConversion);

        // Отвязываем киборга от не-культового ИИ / консоли робототехники.
        if (!HasCultistParent(borg.Owner) && _transponderQuery.HasComp(borg.Owner))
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
                : !_modules.TryReplaceModules(borg, preset.Modules, new EntityWhitelist { Tags = [preset.ModuleTag] },
                    () => TryReplaceBorgBrain(borg, preset.SoulVesselPrototype)))
            return false;

        ApplyClockworkSiliconConversion(borgUid, preset.LawsetId, preset.MindRolePrototype);
        _silicon.ApplyBorgNightVision(borgUid, preset.NightVisionEffect);

        if (!HasCultistParent(borgUid) && _transponderQuery.HasComp(borgUid))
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

    #endregion
}
