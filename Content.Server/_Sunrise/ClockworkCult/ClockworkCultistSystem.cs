using Content.Server._Sunrise.ClockworkCult.GameRule;
using Content.Server.Chat.Managers;
using Content.Shared._Sunrise.ClockworkCult;
using Content.Shared._Sunrise.ClockworkCult.Components;
using Content.Shared._Sunrise.CollectiveMind;
using Content.Shared._Sunrise.FactionEquipment.Components;
using Content.Shared.Actions;
using Content.Shared.Bible;
using Content.Shared.Bible.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Implants;
using Content.Shared.Implants.Components;
using Content.Shared.Inventory;
using Content.Shared.Mind;
using Content.Shared.Mindshield.Components;
using Content.Shared.NPC.Prototypes;
using Content.Shared.NPC.Systems;
using Content.Shared.Popups;
using Content.Shared.Revolutionary.Components;
using Content.Shared.Roles;
using Content.Shared.Roles.Components;
using Content.Shared.Speech.Components;
using Content.Shared.StatusIcon.Components;
using Content.Shared.Storage.EntitySystems;
using Robust.Server.Audio;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.Server._Sunrise.ClockworkCult;

/// <summary>
/// Handles Clockwork cultist lifecycle: conversion, deconversion, actions, and faction alignment.
/// </summary>
public sealed partial class ClockworkCultistSystem : EntitySystem
{
    [Dependency] private AudioSystem _audio = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedActionsSystem _actions = default!;
    [Dependency] private SharedMindSystem _mind = default!;
    [Dependency] private SharedRoleSystem _roles = default!;
    [Dependency] private NpcFactionSystem _faction = default!;
    [Dependency] private IChatManager _chatMan = default!;
    [Dependency] private InventorySystem _inventorySystem = default!;
    [Dependency] private SharedStorageSystem _storageSystem = default!;
    [Dependency] private SharedHandsSystem _handsSystem = default!;
    [Dependency] private ClockworkCultRuleSystem _ruleSystem = default!;

    private static readonly ProtoId<NpcFactionPrototype> ClockworkFactionId = "ClockworkCult";
    private static readonly ProtoId<NpcFactionPrototype> NanoTrasenFactionId = "NanoTrasen";
    private static readonly string CollectiveMindId = "ClockworkCult";

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<ClockworkCultistComponent, ComponentStartup>(OnCultistStartup);
        SubscribeLocalEvent<ClockworkCultistComponent, ComponentShutdown>(OnCultistShutdown);

        SubscribeLocalEvent<MindShieldComponent, ComponentInit>(OnMindShieldInit);
        SubscribeLocalEvent<ClockworkCultistComponent, ImplantImplantedEvent>(OnImplantInserted);
        SubscribeLocalEvent<ClockworkCultistComponent, SunriseBibleUsedEvent>(OnBibleUsed);
        SubscribeLocalEvent<ClockworkCultistComponent, TryDeconvertClockworkCultistEvent>(OnHolyWaterDeconvert);
    }

    public bool IsCultist(EntityUid uid)
    {
        return HasComp<ClockworkCultistComponent>(uid);
    }

    public bool CanConvertToClockwork(EntityUid target)
    {
        if (HasComp<ClockworkCultistComponent>(target))
            return false;

        if (HasComp<MindShieldComponent>(target))
            return false;

        if (HasComp<BibleUserComponent>(target))
            return false;

        if (HasComp<Content.Shared._Sunrise.BloodCult.Components.BloodCultistComponent>(target))
            return false;

        return true;
    }

    public bool TryConvertCultist(EntityUid target, bool giveConversionItem = true, ClockworkCultRuleComponent? rule = null)
    {
        if (!CanConvertToClockwork(target))
            return false;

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

        if (!HasComp<StatusIconComponent>(target))
            EnsureComp<StatusIconComponent>(target);

        var factionMember = EnsureComp<FactionMemberComponent>(target);
        factionMember.Factions.Add(ClockworkFactionId);

        var collective = EnsureComp<CollectiveMindComponent>(target);
        if (!collective.Minds.Contains(CollectiveMindId))
            collective.Minds.Add(CollectiveMindId);

        EnsureComp<RatvarianLanguageComponent>(target);

        _faction.AddFaction(target, ClockworkFactionId);
        _faction.RemoveFaction(target, NanoTrasenFactionId);

        if (_mind.TryGetMind(target, out var targetMindId, out _))
        {
            _roles.MindAddRole(targetMindId, cultistComp.MindRoleCultistPrototypeId);
        }

        GrantClockworkActions(target, cultistComp);

        rule ??= _ruleSystem.GetRule();
        if (rule != null)
        {
            if (rule.IsRevealed)
                EnsureComp<ClockworkRevealedComponent>(target);

            if (TryComp<ActorComponent>(target, out var actor))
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

        _popup.PopupEntity(Loc.GetString("clockwork-cultist-converted"), target, target);
        return true;
    }

    public void GrantClockworkActions(EntityUid uid, ClockworkCultistComponent comp)
    {
        _actions.AddAction(uid, ref comp.StudyVeilAction, comp.ActionStudyVeilPrototypeId);
        _actions.AddAction(uid, ref comp.PrepareMagicAction, comp.ActionPrepareMagicPrototypeId);
        Dirty(uid, comp);
    }

    public void RemoveClockworkActions(EntityUid uid, ClockworkCultistComponent? comp = null)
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

        Dirty(uid, comp);
    }

    public bool TryDeconvertCultist(EntityUid target)
    {
        if (!TryComp<ClockworkCultistComponent>(target, out var cultistComp))
            return false;

        RemoveClockworkActions(target, cultistComp);
        RemComp<ClockworkCultistComponent>(target);
        RemComp<ClockworkRevealedComponent>(target);

        if (TryComp<FactionMemberComponent>(target, out var factionMember))
        {
            factionMember.Factions.Remove(ClockworkFactionId);
            if (factionMember.Factions.Count == 0)
                RemComp<FactionMemberComponent>(target);
        }

        if (TryComp<CollectiveMindComponent>(target, out var collective))
        {
            collective.Minds.Remove(CollectiveMindId);
            if (collective.Minds.Count == 0)
                RemComp<CollectiveMindComponent>(target);
        }

        RemComp<RatvarianLanguageComponent>(target);

        _faction.RemoveFaction(target, ClockworkFactionId);
        _faction.AddFaction(target, NanoTrasenFactionId);

        if (_mind.TryGetMind(target, out var mindId, out var mind))
        {
            _roles.MindRemoveRole<ClockworkCultistRoleComponent>((mindId, mind));
        }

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

        var rule = _ruleSystem.GetRule();
        if (rule != null)
            _ruleSystem.CheckStageProgression(rule);

        return true;
    }

    private void OnCultistStartup(Entity<ClockworkCultistComponent> ent, ref ComponentStartup args)
    {
        var target = ent.Owner;

        if (!HasComp<StatusIconComponent>(target))
            EnsureComp<StatusIconComponent>(target);

        var factionMember = EnsureComp<FactionMemberComponent>(target);
        factionMember.Factions.Add(ClockworkFactionId);

        var collective = EnsureComp<CollectiveMindComponent>(target);
        if (!collective.Minds.Contains(CollectiveMindId))
            collective.Minds.Add(CollectiveMindId);

        EnsureComp<RatvarianLanguageComponent>(target);

        _faction.AddFaction(target, ClockworkFactionId);
        _faction.RemoveFaction(target, NanoTrasenFactionId);

        if (!HasComp<ClockworkSoulVesselComponent>(target))
            GrantClockworkActions(target, ent.Comp);

        var rule = _ruleSystem.GetRule();
        if (rule is { IsRevealed: true })
            EnsureComp<ClockworkRevealedComponent>(target);
    }

    private void OnCultistShutdown(Entity<ClockworkCultistComponent> ent, ref ComponentShutdown args)
    {
        RemoveClockworkActions(ent.Owner, ent.Comp);
    }

    private void OnMindShieldInit(Entity<MindShieldComponent> ent, ref ComponentInit args)
    {
        if (HasComp<ClockworkCultistComponent>(ent.Owner))
            TryDeconvertCultist(ent.Owner);
    }

    private void OnImplantInserted(Entity<ClockworkCultistComponent> ent, ref ImplantImplantedEvent args)
    {
        if (HasComp<MindShieldComponent>(ent.Owner) || HasComp<MindShieldImplantComponent>(args.Implant))
            TryDeconvertCultist(ent.Owner);
    }

    private void OnBibleUsed(Entity<ClockworkCultistComponent> ent, ref SunriseBibleUsedEvent args)
    {
        TryDeconvertCultist(ent.Owner);
    }

    private void OnHolyWaterDeconvert(Entity<ClockworkCultistComponent> ent, ref TryDeconvertClockworkCultistEvent args)
    {
        TryDeconvertCultist(ent.Owner);
    }
}
