using Content.Server.Doors.Systems;
using Content.Server.Electrocution;
using Content.Shared._Sunrise.ClockworkCult.Components;
using Content.Shared._Sunrise.ClockworkCult.Systems;
using Content.Shared._Sunrise.Doors;
using Content.Shared.Doors.Components;
using Content.Shared.Electrocution;
using Content.Shared.Popups;

namespace Content.Server._Sunrise.ClockworkCult.Structures;

/// <summary>
/// Серверная логика зубчатых шлюзов: пропускает культистов
/// и вызывает штатный удар током у чужаков при фактическом отказе в доступе.
/// </summary>
public sealed partial class PinionDoorSystem : SharedPinionDoorSystem
{
    [Dependency] private DoorSystem _doorSystem = default!;
    [Dependency] private ElectrocutionSystem _electrocution = default!;
    [Dependency] private SharedPopupSystem _popup = default!;

    [Dependency] private EntityQuery<DoorComponent> _doorQuery = default!;
    [Dependency] private EntityQuery<ElectrifiedComponent> _electrifiedQuery = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<PinionDoorComponent, DoorOperationDeniedEvent>(OnOperationDenied);
    }

    private void OnOperationDenied(Entity<PinionDoorComponent> ent, ref DoorOperationDeniedEvent args)
    {
        Process(ent, args.User);
    }

    /// <summary>
    /// Проверяет доступ к зубчатому шлюзу; при отказе бьёт неправедника током через <see cref="ElectrocutionSystem"/>,
    /// если дверь не заварена, запитана и истёк кулдаун шока.
    /// </summary>
    public bool Process(Entity<PinionDoorComponent> ent, EntityUid user)
    {
        if (IsClockworkMember(user))
            return true;

        if (_doorQuery.TryGetComponent(ent.Owner, out var door) && door.State == DoorState.Welded)
            return false;

        // PowerWireAction сбрасывает Electrified.Enabled при любом PowerChangedEvent с целыми проводами.
        // У зубчатого шлюза все прочие триггеры шока отключены, поэтому безопасно восстанавливаем флаг перед проверкой питания и кулдауна.
        if (_electrifiedQuery.TryGetComponent(ent.Owner, out var electrified) && !electrified.Enabled)
            _electrocution.SetElectrified((ent.Owner, electrified), true);

        if (!_electrocution.TryDoElectrifiedAct(ent.Owner, user))
            return false;

        _doorSystem.Deny(ent.Owner);
        _popup.PopupEntity(Loc.GetString("clockwork-pinion-door-shocked"), ent.Owner, user, PopupType.MediumCaution);

        return false;
    }
}
