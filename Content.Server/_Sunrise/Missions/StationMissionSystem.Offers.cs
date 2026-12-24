using System.Diagnostics.CodeAnalysis;
using Content.Server._Sunrise.Missions.Components;
using Content.Server._Sunrise.Planets;
using Content.Server._Sunrise.Planets.Components;
using Content.Server.GameTicking;
using Content.Shared._Sunrise.Missions;
using Content.Shared.Random.Helpers;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;

namespace Content.Server._Sunrise.Missions;

public sealed partial class StationMissionSystem
{
    // Предложения на доске: какие миссии подходят и где встанут их цели.

    /// <summary>
    /// Сколько раз искать место, которое не мешает остальным целям той же миссии.
    /// </summary>
    private const int SiteAttempts = 10;

    private void UpdateOffers(Entity<StationMissionsComponent> station)
    {
        var missions = station.Comp;
        var status = GetBoardStatus(station, out var planet);
        if (status != missions.Status)
        {
            missions.Status = status;
            missions.Offers.Clear();
            RefreshConsoles(station);
        }

        if (status != StationMissionBoardStatus.Open
            || _timing.CurTime < missions.CooldownEnd
            || _timing.CurTime < missions.NextOffer
            || _weather.IsHazardWithin(planet.Owner, missions.StormMargin))
        {
            return;
        }

        missions.NextOffer = _timing.CurTime + missions.OfferInterval;

        if (missions.Offers.Count >= missions.OfferCount && !TryRemoveExpiredOffer(station))
            return;

        if (!TryAddOffer(station, planet))
            return;

        AnnounceOffers(station);
        RefreshConsoles(station);
    }

    private StationMissionBoardStatus GetBoardStatus(
        Entity<StationMissionsComponent> station,
        out Entity<PlanetComponent> planet)
    {
        if (!_planet.TryGetStationPlanet(station, out planet))
            return StationMissionBoardStatus.NoPlanet;

        return IsEvacuationWithin(station.Comp.EvacuationMargin)
            ? StationMissionBoardStatus.Evacuation
            : StationMissionBoardStatus.Open;
    }

    /// <summary>
    /// Прилетел ли эвакуационный шаттл или прилетит в пределах этого времени. Учитывает и автоматический вызов.
    /// </summary>
    private bool IsEvacuationWithin(TimeSpan margin)
    {
        if (_emergency.EmergencyShuttleArrived)
            return true;

        if (_roundEnd.ExpectedCountdownEnd is { } arrival)
            return arrival - _timing.CurTime <= margin;

        // Если автоматический вызов выключен, его время совпадает с началом отсчёта.
        var autoCall = _roundEnd.TimeToCallShuttle();
        return autoCall > _roundEnd.AutoCallStartTime
               && autoCall + _roundEnd.DefaultCountdownDuration - _timing.CurTime <= margin;
    }

    private bool TryRemoveExpiredOffer(Entity<StationMissionsComponent> station)
    {
        // Новые предложения встают в конец списка, поэтому первое всегда самое старое.
        var offers = station.Comp.Offers;
        if (offers.Count == 0 || _timing.CurTime < offers[0].ExpireTime || HasOpenConsole(station))
            return false;

        offers.RemoveAt(0);
        return true;
    }

    private bool TryAddOffer(Entity<StationMissionsComponent> station, Entity<PlanetComponent> planet)
    {
        if (!TryPickMission(station, out var mission))
            return false;

        var sites = new List<StationMissionSite>();
        foreach (var entry in mission.Targets)
        {
            for (var i = 0; i < entry.Count; i++)
            {
                if (!TryFindSite(planet, entry, sites, out var tile))
                    return false;

                sites.Add(new StationMissionSite(entry, tile, GetSiteInfo(station, planet, tile)));
            }
        }

        var expireTime = _timing.CurTime + station.Comp.OfferLifetime;
        station.Comp.Offers.Add(new StationMissionOffer(mission.ID, sites, expireTime));
        return true;
    }

    private bool TryPickMission(
        StationMissionsComponent missions,
        [NotNullWhen(true)] out StationMissionPrototype? picked)
    {
        picked = null;

        var weights = new Dictionary<StationMissionPrototype, float>();
        foreach (var id in missions.Missions)
        {
            if (!CanOffer(missions, id))
                continue;

            var mission = ProtoMan.Index(id);
            weights[mission] = mission.Weight;
        }

        if (weights.Count == 0)
            return false;

        picked = _random.Pick(weights);
        return true;
    }

    private bool CanOffer(StationMissionsComponent missions, ProtoId<StationMissionPrototype> id)
    {
        foreach (var offer in missions.Offers)
        {
            if (offer.Mission == id)
                return false;
        }

        var mission = ProtoMan.Index(id);
        if (mission.MaxCompletions is { } limit && missions.Completions.GetValueOrDefault(id) >= limit)
            return false;

        // До начала раунда счётчик времени ещё показывает прошлый раунд.
        var roundTime = _ticker.RunLevel == GameRunLevel.InRound ? _ticker.RoundDuration() : TimeSpan.Zero;
        return roundTime >= mission.EarliestRoundTime && _player.PlayerCount >= mission.MinPlayers;
    }

    /// <summary>
    /// Ищет место для ещё одной цели миссии, у которой уже есть места <paramref name="sites"/>.
    /// </summary>
    private bool TryFindSite(
        Entity<PlanetComponent> planet,
        StationMissionTargetEntry entry,
        List<StationMissionSite> sites,
        out Vector2i tile)
    {
        tile = default;

        var poi = ProtoMan.Index(entry.Poi);
        var query = PlanetPoiSystem.GetQuery(poi, avoidPlayers: true);
        if (entry.ClusterRadius is { } radius && sites.Count > 0)
            query = query with { Near = sites[0].Tile, NearRadius = radius };

        for (var i = 0; i < SiteAttempts; i++)
        {
            if (!_poi.TryFindSpot(planet, query, out tile))
                return false;

            // На планете этих целей ещё нет, и о них поиск не знает.
            if (IsClearOfSites(tile, poi, sites))
                return true;
        }

        return false;
    }

    private bool IsClearOfSites(Vector2i tile, PlanetPoiPrototype poi, List<StationMissionSite> sites)
    {
        foreach (var site in sites)
        {
            if (!PlanetPoiSystem.IsClearOf(ProtoMan.Index(site.Entry.Poi), site.Tile, tile, poi.Radius, poi.Spacing))
                return false;
        }

        return true;
    }

    private StationMissionSiteInfo GetSiteInfo(EntityUid station, Entity<PlanetComponent> planet, Vector2i tile)
    {
        var position = _map.GridTileToWorldPos(planet, Comp<MapGridComponent>(planet), tile);
        var offset = position - planet.Comp.Bounds.Center;

        // Настенные карты нарисованы в осях корпуса, поэтому и сторона света считается по ним.
        if (_station.GetLargestGrid(station) is { } hull)
            offset = (-_transform.GetWorldRotation(hull)).RotateVec(offset);

        var distance = (int) MathF.Round(_planet.GetStationDistance(planet, position));
        return new StationMissionSiteInfo(distance, offset.GetDir());
    }
}
