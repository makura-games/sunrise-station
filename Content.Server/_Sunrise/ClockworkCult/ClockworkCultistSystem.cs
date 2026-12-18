using Content.Server._Sunrise.ClockworkCult.GameRule;
using Content.Server._Sunrise.Silicons;
using Content.Server.Chat.Managers;
using Content.Server._Sunrise.ClockworkCult.Objectives;
using Content.Shared._Sunrise.Bible;
using Content.Shared._Sunrise.ClockworkCult;
using Content.Shared._Sunrise.ClockworkCult.Components;
using Content.Shared._Sunrise.ClockworkCult.Systems;
using Content.Shared._Sunrise.CollectiveMind;
using Content.Shared._Sunrise.FactionEquipment.Components;
using Content.Shared._Sunrise.FactionEquipment.Systems;
using Content.Shared.Actions;
using Content.Shared.Bible.Components;
using Content.Shared.Body;
using Content.Shared.Chemistry.Components.SolutionManager;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Implants.Components;
using Content.Shared.Inventory;
using Content.Shared.Inventory.Events;
using Content.Shared.Mind;
using Content.Shared.Mindshield;
using Content.Shared.Mindshield.Components;
using Content.Shared.NPC.Prototypes;
using Content.Shared.NPC.Systems;
using Content.Shared.Popups;
using Content.Shared.Revolutionary.Components;
using Content.Shared.Roles;
using Content.Shared.Roles.Components;
using Content.Shared.Silicons.Borgs.Components;
using Content.Shared.Silicons.StationAi;
using Content.Shared.StatusIcon.Components;
using Content.Shared.Storage.EntitySystems;
using Robust.Server.Audio;
using Robust.Shared.Containers;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.Server._Sunrise.ClockworkCult;

/// <summary>
/// Управляет обращением, деконвертацией, действиями и фракциями заводного культиста.
/// </summary>
public sealed partial class ClockworkCultistSystem : EntitySystem
{
    [Dependency] private SharedCollectiveMindSystem _collectiveMind = default!;
    [Dependency] private AudioSystem _audio = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedActionsSystem _actions = default!;
    [Dependency] private SharedMindSystem _mind = default!;
    [Dependency] private SharedRoleSystem _roles = default!;
    [Dependency] private MindShieldSystem _mindShield = default!;
    [Dependency] private NpcFactionSystem _faction = default!;
    [Dependency] private FactionMemberSystem _factionMember = default!;
    [Dependency] private IChatManager _chatMan = default!;
    [Dependency] private InventorySystem _inventorySystem = default!;
    [Dependency] private SharedStorageSystem _storageSystem = default!;
    [Dependency] private SharedHandsSystem _handsSystem = default!;
    [Dependency] private SharedClockworkSiliconSystem _silicon = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private ClockworkObjectiveSystem _objectives = default!;
    [Dependency] private ClockworkCultRuleSystem _ruleSystem = default!;
    [Dependency] private SharedSolutionContainerSystem _solutions = default!;
    [Dependency] private BodySystem _body = default!;
    [Dependency] private Content.Shared.Mobs.Systems.MobStateSystem _mobState = default!;
    [Dependency] private Content.Shared._Sunrise.BloodCult.DeconvertCultistEntityEffectSystem _bloodCultDeconversion = default!;
    private static readonly ProtoId<NpcFactionPrototype> BloodCultFaction = "BloodCult";

    [Dependency] private EntityQuery<CogscarabComponent> _scarabQuery = default!;
    [Dependency] private EntityQuery<BorgChassisComponent> _borgChassisQuery = default!;
    [Dependency] private EntityQuery<StationAiHeldComponent> _stationAiHeldQuery = default!;
    [Dependency] private EntityQuery<StationAiCustomizationComponent> _stationAiCustomizationQuery = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<ClockworkCultistComponent, ComponentStartup>(OnCultistStartup);
        SubscribeLocalEvent<ClockworkCultistComponent, ComponentShutdown>(OnCultistShutdown);

        SubscribeLocalEvent<MindShieldComponent, ComponentInit>(OnMindShieldInit);
        SubscribeLocalEvent<ClockworkCultistComponent, EntInsertedIntoContainerMessage>(OnContainerInserted);
        SubscribeLocalEvent<ClockworkCultistComponent, DidEquipEvent>(OnItemEquipped);
        SubscribeLocalEvent<ClockworkCultistComponent, SunriseBiblePrayerCompletedEvent>(OnBiblePrayerCompleted);
        SubscribeLocalEvent<ClockworkCultistComponent, TryDeconvertClockworkCultistEvent>(OnHolyWaterDeconvert);
        SubscribeLocalEvent<ClockworkCultistComponent, BorgAiLinkBlockedEvent>(OnBorgAiLinkBlocked);
        InitializeNotifications();
    }

    private void OnBorgAiLinkBlocked(Entity<ClockworkCultistComponent> ent, ref BorgAiLinkBlockedEvent args)
    {
        args.Blocked = true;
    }

    public bool IsCultist(EntityUid uid)
    {
        return HasComp<ClockworkCultistComponent>(uid);
    }

    public bool CanConvertToClockwork(EntityUid target)
    {
        if (HasComp<ClockworkCultistComponent>(target))
            return false;

        _mindShield.GetMindshieldStatus(target, out var isMindshielded, out _);
        if (isMindshielded || HasComp<MindShieldComponent>(target))
            return false;

        if (HasComp<BibleUserComponent>(target))
            return false;

        if (HasComp<Content.Shared._Sunrise.BloodCult.Components.BloodCultistComponent>(target))
            return false;

        return true;
    }

    /// <summary>Финальная волна снимает несовместимое служение перед штатным обращением.</summary>
    public bool TryConvertFinalWaveHumanoid(Entity<Content.Shared.Humanoid.HumanoidProfileComponent?> ent)
    {
        if (!CanConvertFinalWaveHumanoid(ent))
            return false;
        var target = ent.Owner;
        // Штатная деконверсия снимает теги, роль, цели и действия прежнего культа.
        if (_bloodCultDeconversion.TryDeconvert((target, null)))
            _faction.RemoveFaction(target, BloodCultFaction);
        return TryConvertCultist(target, giveConversionItem: false, silent: true);
    }

    public bool CanConvertFinalWaveHumanoid(Entity<Content.Shared.Humanoid.HumanoidProfileComponent?> ent, bool quiet = false)
    {
        if (!Resolve(ent, ref ent.Comp, false) || TerminatingOrDeleted(ent) || EntityManager.IsQueuedForDeletion(ent) ||
            !_mobState.IsAlive(ent) || HasComp<Content.Shared.Damage.Components.GodmodeComponent>(ent))
            return false;
        var target = ent.Owner;
        if (HasComp<ClockworkCultistComponent>(target) || HasComp<BibleUserComponent>(target) ||
            HasComp<MindShieldComponent>(target))
            return false;
        _mindShield.GetMindshieldStatus(target, out var shielded, out _);
        if (shielded)
            return false;
        return true;
    }

    public bool RewardConversion(EntityUid mind, ClockworkCultRuleComponent? rule = null, int amount = 200)
    {
        rule ??= _ruleSystem.GetRule();
        if (rule == null || rule.HasRisen || !HasComp<MindComponent>(mind) ||
            !_roles.MindHasRole<ClockworkCultistRoleComponent>(mind) || !rule.CountedMinds.Add(mind))
            return false;

        _ruleSystem.AdjustClockworkPower(amount, rule);
        return true;
    }

    public bool TryConvertCultist(EntityUid target, bool giveConversionItem = true, ClockworkCultRuleComponent? rule = null, bool silent = false)
    {
        if (!CanConvertToClockwork(target))
            return false;

        var activeRule = _ruleSystem.GetRuleEntity(expected: rule);
        rule ??= activeRule?.Comp;

        if (HasComp<RevolutionaryComponent>(target))
            RemComp<RevolutionaryComponent>(target);
        if (HasComp<HeadRevolutionaryComponent>(target))
            RemComp<HeadRevolutionaryComponent>(target);

        if (_mind.TryGetMind(target, out var mindId, out _))
        {
            if (_roles.MindHasRole<RevolutionaryRoleComponent>(mindId))
                _roles.MindRemoveRole<RevolutionaryRoleComponent>(mindId);
        }

        var cultistComp = EnsureComp<ClockworkCultistComponent>(target);

        if (_mind.TryGetMind(target, out var targetMindId, out _))
        {
            _roles.MindAddRole(targetMindId, cultistComp.MindRoleCultistPrototypeId);
        }

        _objectives.Bind(target, activeRule?.Owner);
        if (rule != null)
        {
            if (!silent && TryComp<ActorComponent>(target, out var actor))
                _audio.PlayEntity(cultistComp.GreetingSound, Filter.SinglePlayer(actor.PlayerSession), target, false);

            if (giveConversionItem && rule.ConversionItem != null)
            {
                var item = Spawn(rule.ConversionItem.Value, Transform(target).Coordinates);
                if (!_handsSystem.TryPickupAnyHand(target, item))
                {
                    if (_inventorySystem.TryGetSlotEntity(target, "back", out var backPack))
                        _storageSystem.Insert(backPack.Value, item, out _);
                }
            }

            _ruleSystem.CheckStageProgression(rule);
        }

        if (!silent)
            _popup.PopupEntity(Loc.GetString("clockwork-cultist-converted"), target, target);
        return true;
    }

    public void GrantClockworkActions(EntityUid uid, ClockworkCultistComponent comp)
    {
        _actions.AddAction(uid, ref comp.StudyVeilAction, comp.ActionStudyVeilPrototypeId);
        if (!_stationAiHeldQuery.HasComp(uid)
            && !_stationAiCustomizationQuery.HasComp(uid))
        {
            _actions.AddAction(uid, ref comp.PrepareMagicAction, comp.ActionPrepareMagicPrototypeId);
        }
        Dirty(uid, comp);
    }

    public void RemoveClockworkActions(EntityUid uid, ClockworkCultistComponent? comp = null, bool dirty = true)
    {
        if (comp == null && !TryComp(uid, out comp))
            return;

        if (comp.StudyVeilAction != null)
        {
            _actions.RemoveAction(uid, comp.StudyVeilAction);
            comp.StudyVeilAction = null;
        }

        if (comp.PrepareMagicAction != null)
        {
            _actions.RemoveAction(uid, comp.PrepareMagicAction);
            comp.PrepareMagicAction = null;
        }

        if (comp.MidasAction != null)
        {
            _actions.RemoveAction(uid, comp.MidasAction);
            comp.MidasAction = null;
        }

        if (dirty)
            Dirty(uid, comp);
    }

    public bool TryDeconvertCultist(EntityUid target, bool silent = false)
    {
        if (!TryComp<ClockworkCultistComponent>(target, out var cultistComp))
            return false;

        var clockworkFactionId = cultistComp.ClockworkFactionId;
        var nanoTrasenFactionId = cultistComp.NanoTrasenFactionId;
        var collectiveMindId = cultistComp.CollectiveMindId;

        RemoveCultEquipment(target);

        RemComp<ClockworkCultistComponent>(target);
        RemComp<ClockworkRevealedComponent>(target);

        SetCultistFactionMembership(target, clockworkFactionId, nanoTrasenFactionId, isCultist: false);

        if (_collectiveMind.RemoveMind(target, collectiveMindId) &&
            TryComp<CollectiveMindComponent>(target, out var collective) && collective.Minds.Count == 0)
            RemComp<CollectiveMindComponent>(target);

        if (_mind.TryGetMind(target, out var mindId, out var mind))
        {
            _objectives.Remove((mindId, mind));
            if (_roles.MindHasRole<ClockworkCultistRoleComponent>(mindId))
                _roles.MindRemoveRole<ClockworkCultistRoleComponent>((mindId, mind));
        }

        if (!silent)
        {
            _popup.PopupEntity(Loc.GetString("clockwork-cultist-deconverted-popup"), target, target, PopupType.Large);

            if (TryComp<ActorComponent>(target, out var actor))
            {
                _chatMan.ChatMessageToOne(
                    Content.Shared.Chat.ChatChannel.Server,
                    Loc.GetString("clockwork-cultist-deconverted-chat"),
                    Loc.GetString("clockwork-cultist-deconverted-chat"),
                    EntityUid.Invalid,
                    false,
                    actor.PlayerSession.Channel);
            }
        }

        var rule = _ruleSystem.GetRule();
        if (rule != null)
            _ruleSystem.CheckStageProgression(rule);

        return true;
    }

    private void SyncRevealState(EntityUid target, ClockworkCultRuleComponent rule)
    {
        SetBorgGoldEyes(target, rule.PowerRevealed);

        if (!rule.PowerVisualApplied && !rule.CrewVisualApplied)
            return;

        var revealed = EnsureComp<ClockworkRevealedComponent>(target);
        revealed.PowerRevealed = rule.PowerVisualApplied;
        revealed.CrewRevealed = rule.CrewVisualApplied;
        Dirty(target, revealed);
    }

    internal void SetBorgGoldEyes(EntityUid target, bool enabled)
    {
        if (_borgChassisQuery.HasComponent(target) && !_scarabQuery.HasComponent(target))
            _appearance.SetData(target, ClockworkBorgVisuals.GoldEyes, enabled);
    }

    private void OnCultistStartup(Entity<ClockworkCultistComponent> ent, ref ComponentStartup args)
    {
        var target = ent.Owner;
        var cultistComp = ent.Comp;
        _objectives.Bind(target);
        _silicon.ApplyBorgNightVision(target);

        if (!HasComp<StatusIconComponent>(target))
            EnsureComp<StatusIconComponent>(target);

        SetCultistFactionMembership(target, cultistComp.ClockworkFactionId, cultistComp.NanoTrasenFactionId, isCultist: true);

        _collectiveMind.AddMind(target, cultistComp.CollectiveMindId);

        if (!HasComp<ClockworkSoulVesselComponent>(target))
            GrantClockworkActions(target, cultistComp);

        var rule = _ruleSystem.GetRule();
        if (rule != null)
            SyncRevealState(target, rule);
    }

    private void SetCultistFactionMembership(
        EntityUid target,
        ProtoId<NpcFactionPrototype> clockworkFactionId,
        ProtoId<NpcFactionPrototype> nanoTrasenFactionId,
        bool isCultist)
    {
        if (isCultist)
        {
            _factionMember.AddFaction(target, clockworkFactionId);
            _faction.AddFaction(target, clockworkFactionId);
            _faction.RemoveFaction(target, nanoTrasenFactionId);
        }
        else
        {
            _factionMember.RemoveFaction(target, clockworkFactionId);
            _faction.RemoveFaction(target, clockworkFactionId);
            _faction.AddFaction(target, nanoTrasenFactionId);
        }
    }

    private void OnCultistShutdown(Entity<ClockworkCultistComponent> ent, ref ComponentShutdown args)
    {
        if (!TerminatingOrDeleted(ent.Owner))
            SetBorgGoldEyes(ent.Owner, false);

        _silicon.RemoveBorgNightVision(ent.Owner);
        RemoveClockworkActions(ent.Owner, ent.Comp, dirty: false);
    }

    private void OnMindShieldInit(Entity<MindShieldComponent> ent, ref ComponentInit args)
    {
        if (HasComp<ClockworkCultistComponent>(ent.Owner))
            TryDeconvertCultist(ent.Owner);
    }

    private void OnContainerInserted(Entity<ClockworkCultistComponent> ent, ref EntInsertedIntoContainerMessage args)
    {
        if (args.Container.ID != ImplanterComponent.ImplantSlotId)
            return;

        if (HasComp<MindShieldComponent>(args.Entity) || HasComp<MindShieldImplantComponent>(args.Entity))
            TryDeconvertCultist(ent.Owner);
    }

    private void OnItemEquipped(Entity<ClockworkCultistComponent> ent, ref DidEquipEvent args)
    {
        if (HasComp<MindShieldComponent>(args.Equipment))
            TryDeconvertCultist(ent.Owner);
    }

    private void OnBiblePrayerCompleted(Entity<ClockworkCultistComponent> ent, ref SunriseBiblePrayerCompletedEvent args)
    {
        if (args.Handled)
            return;

        if (TryDeconvertCultist(ent.Owner))
            args.Handled = true;
    }

    private void OnHolyWaterDeconvert(Entity<ClockworkCultistComponent> ent, ref TryDeconvertClockworkCultistEvent args)
    {
        var holyWaterReagent = ent.Comp.HolyWaterReagent;
        if (!TryDeconvertCultist(ent.Owner))
            return;

        if (TryComp<SolutionManagerComponent>(ent.Owner, out var manager))
            RemoveHolyWater((ent.Owner, manager));
        foreach (var organ in _body.EnumerateOrgans<SolutionManagerComponent>(ent.Owner))
            RemoveHolyWater((organ.Owner, organ.Comp2));

        void RemoveHolyWater(Entity<SolutionManagerComponent?> owner)
        {
            foreach (var (_, solution) in _solutions.EnumerateSolutions(owner))
            {
                var quantity = solution.Comp.Solution.GetTotalPrototypeQuantity(holyWaterReagent);
                if (quantity > 0)
                    _solutions.RemoveReagent(solution, ent.Comp.HolyWaterReagent, quantity);
            }
        }
    }

    private void RemoveCultEquipment(EntityUid target)
    {
        if (_inventorySystem.TryGetContainerSlotEnumerator(target, out var slots))
        {
            while (slots.NextItem(out var item, out var slot))
            {
                if (TryComp<ClockworkOutsiderReactionComponent>(item, out var reaction) && reaction.IsWearable ||
                    TryComp<RestrictedFactionEquipmentComponent>(item, out var restricted) &&
                    restricted.AllowedUsers.Components is { } components &&
                    Array.IndexOf(components, EntityManager.ComponentFactory.GetComponentName<ClockworkCultistComponent>()) >= 0)
                    _inventorySystem.TryUnequip(target, target, slot.Name, silent: true, force: true);
            }
        }
    }
}
