using System.Diagnostics.CodeAnalysis;
using Content.Server._Sunrise.MapAnnouncements;
using Content.Server._Sunrise.MapMarkers;
using Content.Server._Sunrise.Missions.Components;
using Content.Server._Sunrise.Planets;
using Content.Server._Sunrise.Planets.Components;
using Content.Server._Sunrise.Salvage;
using Content.Server._Sunrise.Weather;
using Content.Server.Administration.Logs;
using Content.Server.Cargo.Systems;
using Content.Server.GameTicking;
using Content.Server.Popups;
using Content.Server.Power.EntitySystems;
using Content.Server.Radio.EntitySystems;
using Content.Server.RoundEnd;
using Content.Server.Shuttles.Systems;
using Content.Server.Station.Systems;
using Content.Shared._Sunrise.Missions;
using Content.Shared.Access.Systems;
using Content.Shared.Database;
using Content.Shared.Maps;
using Content.Shared.Mind;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Content.Shared.Station.Components;
using Robust.Server.GameObjects;
using Robust.Server.Player;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._Sunrise.Missions;

/// <summary>
/// Доска миссий станции: предложения, взятая миссия, её цели и расчёт за неё.
/// </summary>
public sealed partial class StationMissionSystem : EntitySystem
{
    [Dependency] private IAdminLogManager _adminLogger = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private AccessReaderSystem _accessReader = default!;
    [Dependency] private CargoSystem _cargo = default!;
    [Dependency] private EmergencyShuttleSystem _emergency = default!;
    [Dependency] private GameTicker _ticker = default!;
    [Dependency] private MapAnnouncementSystem _announcement = default!;
    [Dependency] private MapMarkerSystem _markers = default!;
    [Dependency] private PlanetPoiSystem _poi = default!;
    [Dependency] private PlanetSystem _planet = default!;
    [Dependency] private PopupSystem _popup = default!;
    [Dependency] private PowerReceiverSystem _power = default!;
    [Dependency] private RadioSystem _radio = default!;
    [Dependency] private RoundEndSystem _roundEnd = default!;
    [Dependency] private SalvageTicketRewardSystem _tickets = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedMindSystem _mind = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private StationSystem _station = default!;
    [Dependency] private TurfSystem _turf = default!;
    [Dependency] private UserInterfaceSystem _ui = default!;
    [Dependency] private WeatherScheduleSystem _weather = default!;

    [Dependency] private EntityQuery<ActiveStationMissionComponent> _activeQuery = default!;
    [Dependency] private EntityQuery<MapMarkerComponent> _markerQuery = default!;
    [Dependency] private EntityQuery<MissionTargetComponent> _targetQuery = default!;
    [Dependency] private EntityQuery<MobStateComponent> _mobQuery = default!;
    [Dependency] private EntityQuery<StationMemberComponent> _memberQuery = default!;

    private static readonly TimeSpan UpdateInterval = TimeSpan.FromSeconds(1);

    public override void Initialize()
    {
        base.Initialize();

        InitializeTargets();
        InitializeConsole();
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var stations = EntityQueryEnumerator<StationMissionsComponent>();
        while (stations.MoveNext(out var uid, out var missions))
        {
            if (_timing.CurTime < missions.NextUpdate)
                continue;

            missions.NextUpdate = _timing.CurTime + UpdateInterval;

            if (_activeQuery.TryComp(uid, out var active))
                UpdateActive((uid, missions, active));
            else
                UpdateOffers((uid, missions));
        }
    }

    /// <summary>
    /// Берёт миссию с доски станции и ставит её цели на планете.
    /// </summary>
    /// <param name="station">Станция, которая берётся за миссию.</param>
    /// <param name="mission">Миссия, которую доска предлагает сейчас.</param>
    /// <param name="user">Кто её взял, для журнала администрации.</param>
    /// <returns>False, если станция занята, миссию уже не предлагают или для целей не нашлось места.</returns>
    public bool TryAccept(
        Entity<StationMissionsComponent> station,
        ProtoId<StationMissionPrototype> mission,
        EntityUid? user)
    {
        if (!CanAccept(station, mission, out var offer, out var planet))
            return false;

        if (!TryStart(station, planet, offer))
        {
            // Со второго раза место тоже вряд ли найдётся, пусть доска предложит что-нибудь другое.
            station.Comp.Offers.Remove(offer);
            RefreshConsoles(station);
            return false;
        }

        station.Comp.Offers.Clear();
        _adminLogger.Add(LogType.Action,
            LogImpact.Low,
            $"{ToPrettyString(user):player} accepted station mission {mission.Id:mission} " +
            $"for {ToPrettyString(station.Owner):station}");

        var prototype = ProtoMan.Index(mission);
        Announce(station,
            planet,
            Loc.GetString("sunrise-missions-announcement-accepted",
                ("mission", Loc.GetString(prototype.Name)),
                ("minutes", (int) (prototype.TimeLimit?.TotalMinutes ?? 0))));
        RefreshConsoles(station);
        return true;
    }

    /// <summary>
    /// Завершает идущую миссию: убирает метки, рассчитывается за успех и начинает перерыв.
    /// Провал ничего не отнимает.
    /// </summary>
    public void Finish(Entity<StationMissionsComponent> station, bool success)
    {
        if (!_activeQuery.TryComp(station, out var active))
            return;

        var id = active.Mission;
        var mission = ProtoMan.Index(id);
        var participants = GetLivingParticipants(active);

        RemComp<ActiveStationMissionComponent>(station);
        station.Comp.CooldownEnd = _timing.CurTime + station.Comp.Cooldown;
        station.Comp.OffersAnnounced = false;

        if (success)
        {
            station.Comp.Completions[id] = station.Comp.Completions.GetValueOrDefault(id) + 1;
            Reward(station, mission, participants);
        }

        if (_planet.TryGetStationPlanet(station, out var planet))
        {
            var message = success
                ? "sunrise-missions-announcement-completed"
                : "sunrise-missions-announcement-failed";
            Announce(station, planet, Loc.GetString(message, ("mission", Loc.GetString(mission.Name))));
        }

        RefreshConsoles(station);

        var ev = new StationMissionFinishedEvent(station, id, success);
        RaiseLocalEvent(station, ref ev, true);
    }

    /// <summary>
    /// Стоит ли сущность на корпусе станции. Земля планеты тоже числится за станцией, но корпусом не считается.
    /// </summary>
    public bool IsOnStation(TransformComponent xform, EntityUid station)
    {
        return xform.GridUid is { } grid
               && grid != xform.MapUid
               && _memberQuery.TryComp(grid, out var member)
               && member.Station == station;
    }

    private bool CanAccept(
        Entity<StationMissionsComponent> station,
        ProtoId<StationMissionPrototype> mission,
        [NotNullWhen(true)] out StationMissionOffer? offer,
        out Entity<PlanetComponent> planet)
    {
        offer = null;
        planet = default;

        if (_activeQuery.HasComp(station) || GetBoardStatus(station, out planet) != StationMissionBoardStatus.Open)
            return false;

        foreach (var current in station.Comp.Offers)
        {
            if (current.Mission != mission)
                continue;

            offer = current;
            return true;
        }

        return false;
    }

    private void UpdateActive(Entity<StationMissionsComponent, ActiveStationMissionComponent> station)
    {
        var active = station.Comp2;
        CollectParticipants((station, active));

        if (active.Completed >= active.Required)
            Finish((station, station.Comp1), true);
        else if (_timing.CurTime >= active.EndTime || active.Completed + CountRemaining(active) < active.Required)
            Finish((station, station.Comp1), false);
        else
            UpdateMarkers((station, station.Comp1, active));
    }

    private void CollectParticipants(Entity<ActiveStationMissionComponent> station)
    {
        var range = ProtoMan.Index(station.Comp.Mission).ParticipantRange;
        var players = EntityQueryEnumerator<ActorComponent, MobStateComponent, TransformComponent>();
        while (players.MoveNext(out var uid, out _, out var mob, out var xform))
        {
            // Экипаж, который просто работает у ближней цели, в миссии не участвует.
            if (mob.CurrentState == MobState.Alive
                && !IsOnStation(xform, station)
                && IsNearTarget(station, xform, range))
            {
                AddParticipant(station, uid);
            }
        }
    }

    private void AddParticipant(ActiveStationMissionComponent active, EntityUid mob)
    {
        if (_mind.TryGetMind(mob, out var mind, out _))
            active.Participants.Add(mind);
    }

    /// <summary>
    /// Тела участников, которые дожили до конца миссии. Раненые в критическом состоянии тоже считаются.
    /// </summary>
    private List<EntityUid> GetLivingParticipants(ActiveStationMissionComponent active)
    {
        var participants = new List<EntityUid>();
        foreach (var uid in active.Participants)
        {
            if (TryComp<MindComponent>(uid, out var mind)
                && mind.OwnedEntity is { } body
                && _mobQuery.TryComp(body, out var mob)
                && mob.CurrentState != MobState.Dead)
            {
                participants.Add(body);
            }
        }

        return participants;
    }

    private void Reward(EntityUid station, StationMissionPrototype mission, List<EntityUid> participants)
    {
        var args = new StationMissionRewardArgs(station, participants, EntityManager);
        foreach (var reward in mission.Rewards)
        {
            reward.Apply(args);
        }

        if (mission.ParticipantTickets <= 0)
            return;

        foreach (var participant in participants)
        {
            _tickets.Give(participant, mission.ParticipantTickets);
        }
    }

    private void Announce(StationMissionsComponent missions, EntityUid planet, string message)
    {
        _announcement.Announce(Transform(planet).MapID, message, missions.AnnouncementSound, missions.Color);
    }
}

/// <summary>
/// Миссия станции закончилась. Направляется на станцию и рассылается всем.
/// </summary>
/// <param name="Station">Станция, которая выполняла миссию.</param>
/// <param name="Mission">Прототип миссии.</param>
/// <param name="Success">Выполнена ли она.</param>
[ByRefEvent]
public readonly record struct StationMissionFinishedEvent(
    EntityUid Station,
    ProtoId<StationMissionPrototype> Mission,
    bool Success);
