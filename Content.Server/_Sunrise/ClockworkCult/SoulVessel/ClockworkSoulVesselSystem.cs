using Content.Server._Sunrise.ClockworkCult.Silicons;
using Content.Server._Sunrise.Soul;
using Content.Shared._Sunrise.ClockworkCult.Components;
using Content.Shared.Mind;
using Content.Shared.Mind.Components;
using Content.Shared.Popups;
using Content.Shared.Roles;
using Content.Shared.Silicons.Borgs.Components;
using Robust.Shared.Containers;

namespace Content.Server._Sunrise.ClockworkCult.SoulVessel;

/// <summary>
/// Выдаёт культовую роль разуму в сосуде, снимает её после извлечения и обращает борга при установке сосуда.
/// </summary>
public sealed partial class ClockworkSoulVesselSystem : EntitySystem
{
    [Dependency] private SharedMindSystem _mind = default!;
    [Dependency] private SharedRoleSystem _roles = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private ClockworkCultistSystem _cultist = default!;
    [Dependency] private ClockworkBorgUpgradeSystem _borgUpgrade = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<ClockworkSoulVesselComponent, MindAddedMessage>(OnMindAdded);
        SubscribeLocalEvent<ClockworkSoulVesselComponent, SoulVesselEmptyingEvent>(OnVesselEmptying);
        SubscribeLocalEvent<ClockworkSoulVesselComponent, EntGotInsertedIntoContainerMessage>(OnVesselGotInserted);
    }

    private void OnMindAdded(Entity<ClockworkSoulVesselComponent> ent, ref MindAddedMessage args)
    {
        InitVesselCultist(ent.Owner);
    }

    private void OnVesselEmptying(Entity<ClockworkSoulVesselComponent> ent, ref SoulVesselEmptyingEvent args)
    {
        if (args.ReleasedMind is { } mindId && _roles.MindHasRole<ClockworkCultistRoleComponent>(mindId))
            _roles.MindRemoveRole<ClockworkCultistRoleComponent>(mindId);
        _cultist.TryDeconvertCultist(ent.Owner);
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

    /// <summary>Добавляет культовую роль разуму в сосуде и сообщает игроку о принадлежности Ратвару.</summary>
    public void InitVesselCultist(EntityUid vessel)
    {
        var cultist = EnsureComp<ClockworkCultistComponent>(vessel);
        if (_mind.TryGetMind(vessel, out var mindId, out _) && !_roles.MindHasRole<ClockworkCultistRoleComponent>(mindId))
            _roles.MindAddRole(mindId, cultist.MindRoleCultistPrototypeId);

        _popup.PopupEntity(Loc.GetString("clockwork-altar-belong-to-me"), vessel, vessel, PopupType.Large);
    }
}
