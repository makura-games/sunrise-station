using Content.Server.Ghost.Roles;
using Content.Server.Ghost.Roles.Components;
using Content.Server.Roles;
using Content.Server.Silicons.Laws;
using Content.Shared._Sunrise.ItemEnchant;
using Content.Shared._Sunrise.ClockworkCult.Components;
using Content.Shared._Sunrise.CollectiveMind;
using Content.Shared._Sunrise.FactionEquipment.Components;
using Content.Shared.Interaction.Events;
using Content.Shared.Mind;
using Content.Shared.Mind.Components;
using Content.Shared.NPC.Prototypes;
using Content.Shared.NPC.Systems;
using Content.Shared.Popups;
using Content.Shared.Roles;
using Content.Shared.Silicons.Borgs.Components;
using Content.Shared.Silicons.Laws;
using Content.Shared.Silicons.Laws.Components;
using Content.Shared.Speech.Components;
using Robust.Server.Audio;
using Robust.Shared.Audio;
using Robust.Shared.Containers;
using Robust.Shared.Prototypes;

namespace Content.Server._Sunrise.ClockworkCult.SoulVessel;

public sealed partial class ClockworkSoulVesselSystem : EntitySystem
{
    [Dependency] private SharedMindSystem _mind = default!;
    [Dependency] private SharedRoleSystem _roles = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private AudioSystem _audio = default!;
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private ToggleableGhostRoleSystem _toggleableGhostRole = default!;
    [Dependency] private NpcFactionSystem _faction = default!;
    [Dependency] private SiliconLawSystem _siliconLaw = default!;

    [Dependency] private EntityQuery<ClockworkCultistComponent> _cultistQuery = default!;
    [Dependency] private EntityQuery<ClockworkSoulVesselComponent> _vesselQuery = default!;
    [Dependency] private EntityQuery<MindContainerComponent> _mindContainerQuery = default!;

    private static readonly ProtoId<NpcFactionPrototype> ClockworkFactionId = "ClockworkCult";
    private static readonly ProtoId<NpcFactionPrototype> NanoTrasenFactionId = "NanoTrasen";
    private static readonly EntProtoId MindRoleCultistPrototypeId = "MindRoleClockworkCultist";
    private static readonly ProtoId<SiliconLawsetPrototype> RatvarLawsetId = "RatvarLawset";

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<ClockworkSoulVesselComponent, UseInHandEvent>(OnUseInHand);
        SubscribeLocalEvent<ClockworkSoulVesselComponent, MindAddedMessage>(OnMindAdded);
        SubscribeLocalEvent<ClockworkSoulVesselComponent, EntGotInsertedIntoContainerMessage>(OnVesselGotInserted);
        SubscribeLocalEvent<ConvertSiliconToClockworkEvent>(OnConvertSilicon);
    }

    private void OnConvertSilicon(ConvertSiliconToClockworkEvent ev)
    {
        ConvertBorgToRatvar(ev.Target);
    }

    private void OnUseInHand(Entity<ClockworkSoulVesselComponent> ent, ref UseInHandEvent args)
    {
        if (args.Handled)
            return;

        if (TryActivateVessel(ent, args.User))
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
        if (!_cultistQuery.HasComp(user))
        {
            if (!quiet)
                _popup.PopupClient(Loc.GetString("clockwork-soul-vessel-not-cultist"), vessel.Owner, user, PopupType.SmallCaution);
            return false;
        }

        if (_mind.TryGetMind(vessel.Owner, out _, out _))
        {
            if (!quiet)
                _popup.PopupClient(Loc.GetString("clockwork-soul-vessel-full"), vessel.Owner, user, PopupType.Medium);
            return false;
        }

        if (HasComp<GhostTakeoverAvailableComponent>(vessel.Owner))
        {
            if (!quiet)
                _popup.PopupClient(Loc.GetString("clockwork-soul-vessel-searching-already"), vessel.Owner, user, PopupType.Medium);
            return false;
        }

        return true;
    }

    private void DoActivateVessel(Entity<ClockworkSoulVesselComponent> vessel, EntityUid user)
    {
        _toggleableGhostRole.ActivateGhostRole(vessel.Owner);
        _popup.PopupEntity(Loc.GetString("clockwork-soul-vessel-start-search"), vessel.Owner, user);
    }

    private void OnMindAdded(Entity<ClockworkSoulVesselComponent> ent, ref MindAddedMessage args)
    {
        InitVesselCultist(ent.Owner);
    }

    public void InitVesselCultist(EntityUid vessel)
    {
        EnsureComp<ClockworkCultistComponent>(vessel);

        var factionMember = EnsureComp<FactionMemberComponent>(vessel);
        if (!factionMember.Factions.Contains(ClockworkFactionId))
            factionMember.Factions.Add(ClockworkFactionId);

        var collective = EnsureComp<CollectiveMindComponent>(vessel);
        if (!collective.Minds.Contains("ClockworkCult"))
            collective.Minds.Add("ClockworkCult");

        EnsureComp<RatvarianLanguageComponent>(vessel);

        _faction.AddFaction(vessel, ClockworkFactionId);
        _faction.RemoveFaction(vessel, NanoTrasenFactionId);

        if (_mind.TryGetMind(vessel, out var mindId, out _))
        {
            _roles.MindAddRole(mindId, MindRoleCultistPrototypeId);
        }

        _appearance.SetData(vessel, ToggleableGhostRoleVisuals.Status, ToggleableGhostRoleStatus.On);
        _popup.PopupEntity(Loc.GetString("clockwork-altar-belong-to-me"), vessel, vessel, PopupType.Large);
    }

    private void OnVesselGotInserted(Entity<ClockworkSoulVesselComponent> ent, ref EntGotInsertedIntoContainerMessage args)
    {
        var container = args.Container;
        if (TryComp<BorgChassisComponent>(container.Owner, out var chassis) && container.ID == chassis.BrainContainerId)
        {
            ConvertBorgToRatvar(container.Owner);
        }
    }

    public void ConvertBorgToRatvar(EntityUid borg)
    {
        EnsureComp<ClockworkCultistComponent>(borg);

        var faction = EnsureComp<FactionMemberComponent>(borg);
        if (!faction.Factions.Contains(ClockworkFactionId))
            faction.Factions.Add(ClockworkFactionId);

        _faction.AddFaction(borg, ClockworkFactionId);
        _faction.RemoveFaction(borg, NanoTrasenFactionId);

        var collective = EnsureComp<CollectiveMindComponent>(borg);
        if (!collective.Minds.Contains("ClockworkCult"))
            collective.Minds.Add("ClockworkCult");

        EnsureComp<RatvarianLanguageComponent>(borg);

        if (_mind.TryGetMind(borg, out var mindId, out _))
        {
            _roles.MindAddRole(mindId, MindRoleCultistPrototypeId);
        }

        var ratvarLaws = _siliconLaw.GetLawset(RatvarLawsetId);
        _siliconLaw.SetLaws(ratvarLaws.Laws, borg);

        _audio.PlayPvs(new SoundPathSpecifier("/Audio/_Sunrise/ClockworkCult/reconstruct.ogg"), borg);
        _popup.PopupEntity(Loc.GetString("clockwork-borg-converted"), borg, PopupType.Large);
    }
}
