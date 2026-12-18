using System.Linq;
using Content.Shared.DeviceNetwork.Events;
using Content.Shared.Medical.CrewMonitoring;
using Content.Shared.Pinpointer;
using Content.Shared.PowerCell;
using Robust.Server.GameObjects;
// Sunrise-start перейти к месту клика для ИИ
using System;
using Content.Server.Silicons.StationAi;
using Robust.Shared.Log;
using Content.Shared.Silicons.StationAi;
using Robust.Shared.Map;
// Sunrise-end


namespace Content.Server.Medical.CrewMonitoring;

public sealed partial class CrewMonitoringConsoleSystem : EntitySystem
{
    [Dependency] private PowerCellSystem _cell = default!;
    [Dependency] private UserInterfaceSystem _uiSystem = default!;
    // Sunrise-start перейти к месту клика для ИИ
    [Dependency] private readonly StationAiSystem _stationAiSystem = default!;

    private readonly ISawmill _sawmill = Logger.GetSawmill("crewmonitoring");
    // Sunrise-end

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<CrewMonitoringConsoleComponent, ComponentRemove>(OnRemove);
        SubscribeLocalEvent<CrewMonitoringConsoleComponent, BoundUIOpenedEvent>(OnUIOpened);
        SubscribeLocalEvent<CrewMonitoringConsoleComponent, CrewMonitoringWarpRequestMessage>(OnWarpRequest); // Sunrise-add перейти к месту клика для ИИ

        InitializeAlert(); // Sunrise - Add
    }

    private void OnRemove(EntityUid uid, CrewMonitoringConsoleComponent component, ComponentRemove args)
    {
        component.ConnectedSensors.Clear();
    }

    [SubscribeLocalEvent]
    private void OnSuitSensorBroadcast(Entity<CrewMonitoringConsoleComponent> ent, ref DeviceNetworkPacketEvent<BroadcastSuitSensorStatePayload> args)
    {
        if (args.Data.MapId != Transform(ent.Owner).MapID)
            return;

        ent.Comp.ConnectedSensors = args.Data.SensorStatus;
        UpdateUserInterface(ent, ent.Comp);
    }

    private void OnUIOpened(EntityUid uid, CrewMonitoringConsoleComponent component, BoundUIOpenedEvent args)
    {
        if (!_cell.TryUseActivatableCharge(uid))
            return;

        UpdateUserInterface(uid, component);
    }

    private void UpdateUserInterface(EntityUid uid, CrewMonitoringConsoleComponent? component = null)
    {
        if (!Resolve(uid, ref component))
            return;

        if (!_uiSystem.IsUiOpen(uid, CrewMonitoringUIKey.Key))
            return;

        // The grid must have a NavMapComponent to visualize the map in the UI
        var xform = Transform(uid);

        if (xform.GridUid != null)
            EnsureComp<NavMapComponent>(xform.GridUid.Value);

        // Update all sensors info
        var allSensors = component.ConnectedSensors.Values.ToList();

        // Sunrise - Start
        ApplyFilter(uid, ref allSensors);

        var corpseAlertEnabled = TryComp(uid, out CrewMonitoringCorpseAlertComponent? alert) && alert.DoCorpseAlert;
        _uiSystem.SetUiState(uid, CrewMonitoringUIKey.Key, new CrewMonitoringState(allSensors, corpseAlertEnabled));
        // Sunrise - End
    }
    // Sunrise-start перейти к месту клика для ИИ
    private void OnWarpRequest(EntityUid uid, CrewMonitoringConsoleComponent component, ref CrewMonitoringWarpRequestMessage args)
    {
        if (args.Actor is not { Valid: true } actor)
        {
            _sawmill.Warning($"Received crew monitor warp request with no valid actor for console {uid}.");
            return;
        }

        if (!HasComp<StationAiHeldComponent>(actor))
        {
            _sawmill.Warning($"Entity {Name(actor)} ({actor}) attempted to warp via crew monitor {uid} without StationAiHeldComponent.");
            return;
        }

        EntityCoordinates coordinates;
        try
        {
            coordinates = GetCoordinates(args.Coordinates);
        }
        catch (Exception e)
        {
            _sawmill.Error($"Failed to convert network coordinates {args.Coordinates} for crew monitor warp request from {Name(actor)} ({actor}).", e);
            return;
        }

        if (!_stationAiSystem.TryWarpEyeToCoordinates(actor, coordinates))
        {
            _sawmill.Debug($"Crew monitor warp request from {Name(actor)} ({actor}) to {coordinates} was rejected.");
        }
    }
    // Sunrise-end
}
