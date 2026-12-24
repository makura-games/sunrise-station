using Content.Server._Sunrise.Missions.Components;
using Content.Shared._Sunrise.Missions;
using Robust.Shared.Prototypes;

namespace Content.Server._Sunrise.Missions;

public sealed partial class StationMissionSystem
{
    // Консоль доски: что видит игрок и как он берёт миссию.

    private void InitializeConsole()
    {
        Subs.BuiEvents<StationMissionConsoleComponent>(StationMissionConsoleUiKey.Key,
            subs =>
            {
                subs.Event<BoundUIOpenedEvent>(OnConsoleOpened);
                subs.Event<StationMissionAcceptMessage>(OnAcceptMessage);
            });
    }

    private void OnConsoleOpened(Entity<StationMissionConsoleComponent> ent, ref BoundUIOpenedEvent args)
    {
        _ui.SetUiState(ent.Owner, StationMissionConsoleUiKey.Key, GetConsoleState(_station.GetOwningStation(ent)));
    }

    private void OnAcceptMessage(Entity<StationMissionConsoleComponent> ent, ref StationMissionAcceptMessage args)
    {
        if (!_accessReader.IsAllowed(args.Actor, ent))
        {
            Deny(ent, args.Actor, "sunrise-missions-popup-no-access");
            return;
        }

        // Пока игрок читал описание, миссию мог взять кто-то другой.
        if (_station.GetOwningStation(ent) is not { } station
            || !TryComp<StationMissionsComponent>(station, out var missions)
            || !TryAccept((station, missions), args.Mission, args.Actor))
        {
            Deny(ent, args.Actor, "sunrise-missions-popup-unavailable");
        }
    }

    private void Deny(Entity<StationMissionConsoleComponent> console, EntityUid user, LocId message)
    {
        // Сообщение над доской спряталось бы под её же окном.
        _popup.PopupCursor(Loc.GetString(message), user);
        _audio.PlayPvs(console.Comp.ErrorSound, console);
    }

    /// <summary>
    /// Обновляет открытые доски станции.
    /// </summary>
    private void RefreshConsoles(EntityUid station)
    {
        StationMissionConsoleState? state = null;

        var consoles = EntityQueryEnumerator<StationMissionConsoleComponent>();
        while (consoles.MoveNext(out var uid, out _))
        {
            if (IsOpenConsole(uid, station))
                _ui.SetUiState(uid, StationMissionConsoleUiKey.Key, state ??= GetConsoleState(station));
        }
    }

    private bool HasOpenConsole(EntityUid station)
    {
        var consoles = EntityQueryEnumerator<StationMissionConsoleComponent>();
        while (consoles.MoveNext(out var uid, out _))
        {
            if (IsOpenConsole(uid, station))
                return true;
        }

        return false;
    }

    private bool IsOpenConsole(EntityUid console, EntityUid station)
    {
        return _ui.IsUiOpen(console, StationMissionConsoleUiKey.Key) && _station.GetOwningStation(console) == station;
    }

    private void AnnounceOffers(Entity<StationMissionsComponent> station)
    {
        if (station.Comp.OffersAnnounced)
            return;

        var consoles = EntityQueryEnumerator<StationMissionConsoleComponent>();
        while (consoles.MoveNext(out var uid, out var console))
        {
            if (!_power.IsPowered(uid) || _station.GetOwningStation(uid) != station.Owner)
                continue;

            station.Comp.OffersAnnounced = true;
            _radio.SendRadioMessage(uid, Loc.GetString("sunrise-missions-radio-offers"), console.Channel, uid);
            return;
        }
    }

    private StationMissionConsoleState GetConsoleState(EntityUid? station)
    {
        var offers = new List<StationMissionInfo>();
        if (!TryComp<StationMissionsComponent>(station, out var missions))
            return new StationMissionConsoleState(StationMissionBoardStatus.NoPlanet, offers, null, null);

        foreach (var offer in missions.Offers)
        {
            offers.Add(GetMissionInfo(offer.Mission, offer.Sites));
        }

        StationMissionProgress? progress = null;
        if (_activeQuery.TryComp(station, out var active))
        {
            progress = new StationMissionProgress(GetMissionInfo(active.Mission, active.Sites),
                active.Completed,
                active.Required,
                active.EndTime);
        }

        TimeSpan? nextOffers = missions.CooldownEnd > _timing.CurTime ? missions.CooldownEnd : null;
        return new StationMissionConsoleState(missions.Status, offers, progress, nextOffers);
    }

    private StationMissionInfo GetMissionInfo(ProtoId<StationMissionPrototype> id, List<StationMissionSite> sites)
    {
        var mission = ProtoMan.Index(id);

        var places = new List<StationMissionSiteInfo>(sites.Count);
        foreach (var site in sites)
        {
            places.Add(site.Info);
        }

        places.Sort((a, b) => a.Distance.CompareTo(b.Distance));

        return new StationMissionInfo(mission.ID,
            mission.Name,
            mission.Description,
            mission.Crew,
            mission.RewardDescription,
            mission.ParticipantTickets,
            mission.TimeLimit,
            places);
    }
}
