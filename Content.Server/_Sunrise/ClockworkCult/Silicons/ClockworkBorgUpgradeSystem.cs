using Content.Server.Roles;
using Content.Server.Silicons.Laws;
using Content.Shared._Sunrise.ClockworkCult.Components;
using Content.Shared._Sunrise.CollectiveMind;
using Content.Shared._Sunrise.FactionEquipment.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Mind;
using Content.Shared.Movement.Components;
using Content.Shared.Movement.Systems;
using Content.Shared.NPC.Prototypes;
using Content.Shared.NPC.Systems;
using Content.Shared.Popups;
using Content.Shared.Roles;
using Content.Shared.Silicons.Borgs.Components;
using Content.Shared.Silicons.Laws;
using Content.Shared.Speech.Components;
using Robust.Server.Audio;
using Robust.Shared.Prototypes;

namespace Content.Server._Sunrise.ClockworkCult.Silicons;

public sealed partial class ClockworkBorgUpgradeSystem : EntitySystem
{
    [Dependency] private SharedMindSystem _mind = default!;
    [Dependency] private SharedRoleSystem _roles = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private AudioSystem _audio = default!;
    [Dependency] private NpcFactionSystem _faction = default!;
    [Dependency] private SiliconLawSystem _siliconLaw = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private MovementSpeedModifierSystem _movementSpeedModifier = default!;

    [Dependency] private EntityQuery<ClockworkCultistComponent> _cultistQuery = default!;
    [Dependency] private EntityQuery<ClockworkBorgUpgradeComponent> _upgradeQuery = default!;
    [Dependency] private EntityQuery<MovementSpeedModifierComponent> _speedQuery = default!;
    [Dependency] private EntityQuery<TransformComponent> _xformQuery = default!;

    private static readonly ProtoId<NpcFactionPrototype> ClockworkFactionId = "ClockworkCult";
    private static readonly ProtoId<NpcFactionPrototype> NanoTrasenFactionId = "NanoTrasen";
    private static readonly EntProtoId MindRoleCultistPrototypeId = "MindRoleClockworkCultist";
    private static readonly ProtoId<SiliconLawsetPrototype> RatvarLawsetId = "RatvarLawset";

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<BorgChassisComponent, InteractUsingEvent>(OnBorgInteractUsing);
    }

    private void OnBorgInteractUsing(Entity<BorgChassisComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled)
            return;

        if (TryUpgradeBorg(ent, args.User, args.Used))
            args.Handled = true;
    }

    public bool TryUpgradeBorg(Entity<BorgChassisComponent> borg, EntityUid user, EntityUid used)
    {
        if (!CanUpgradeBorg(borg, user, used))
            return false;

        DoUpgradeBorg(borg, user, used);
        return true;
    }

    public bool CanUpgradeBorg(Entity<BorgChassisComponent> borg, EntityUid user, EntityUid used, bool quiet = false)
    {
        if (!_upgradeQuery.TryGetComponent(used, out _))
            return false;

        if (!_cultistQuery.HasComp(user))
        {
            if (!quiet)
                _popup.PopupClient(Loc.GetString("clockwork-borg-upgrade-not-cultist"), borg.Owner, user, PopupType.SmallCaution);
            return false;
        }

        return true;
    }

    private void DoUpgradeBorg(Entity<BorgChassisComponent> borg, EntityUid user, EntityUid used)
    {
        if (!_upgradeQuery.TryGetComponent(used, out var upgradeComp))
            return;

        QueueDel(used);

        var borgUid = borg.Owner;

        EnsureComp<ClockworkCultistComponent>(borgUid);

        var faction = EnsureComp<FactionMemberComponent>(borgUid);
        if (!faction.Factions.Contains(ClockworkFactionId))
            faction.Factions.Add(ClockworkFactionId);

        _faction.AddFaction(borgUid, ClockworkFactionId);
        _faction.RemoveFaction(borgUid, NanoTrasenFactionId);

        var collective = EnsureComp<CollectiveMindComponent>(borgUid);
        if (!collective.Minds.Contains("ClockworkCult"))
            collective.Minds.Add("ClockworkCult");

        EnsureComp<RatvarianLanguageComponent>(borgUid);

        if (_mind.TryGetMind(borgUid, out var mindId, out _))
        {
            _roles.MindAddRole(mindId, MindRoleCultistPrototypeId);
        }

        var ratvarLaws = _siliconLaw.GetLawset(RatvarLawsetId);
        _siliconLaw.SetLaws(ratvarLaws.Laws, borgUid);

        var coords = _xformQuery.GetComponent(borgUid).Coordinates;
        var spear = Spawn("SunriseRatvarianSpear", coords);
        var tool = Spawn("SunriseClockworkOmnitool", coords);

        if (!_hands.TryPickupAnyHand(borgUid, spear))
        {
        }

        if (!_hands.TryPickupAnyHand(borgUid, tool))
        {
        }

        if (_speedQuery.TryGetComponent(borgUid, out var speed))
        {
            _movementSpeedModifier.ChangeBaseSpeed(borgUid, speed.BaseWalkSpeed + upgradeComp.WalkSpeedBonus, speed.BaseSprintSpeed + upgradeComp.SprintSpeedBonus, speed.Acceleration, speed);
        }

        if (upgradeComp.UpgradeSound != null)
            _audio.PlayPvs(upgradeComp.UpgradeSound, borgUid);

        _popup.PopupEntity(Loc.GetString("clockwork-borg-upgraded"), borgUid, PopupType.Large);
    }
}
