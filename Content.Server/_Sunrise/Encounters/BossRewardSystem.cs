using Content.Server._Sunrise.MapAnnouncements;
using Content.Server._Sunrise.Salvage;
using Content.Server._Sunrise.TileAttacks;
using Content.Shared.EntityTable;
using Content.Shared.Maps;
using Content.Shared.Physics;
using Content.Shared.StepTrigger.Components;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Random;

namespace Content.Server._Sunrise.Encounters;

/// <summary>
/// Раздаёт награды за победу над боссом и объявляет о ней.
/// </summary>
public sealed partial class BossRewardSystem : EntitySystem
{
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private EntityTableSystem _entityTable = default!;
    [Dependency] private MapAnnouncementSystem _announcement = default!;
    [Dependency] private SalvageTicketRewardSystem _tickets = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private TurfSystem _turf = default!;

    [Dependency] private EntityQuery<MapGridComponent> _gridQuery = default!;
    [Dependency] private EntityQuery<StepTriggerComponent> _stepTriggerQuery = default!;

    // На сколько тайлов от тела искать место для добычи.
    private const int LootSearchRadius = 8;

    // Чтобы вещи не лежали точно друг на друге.
    private const float LootScatter = 0.3f;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<BossRewardComponent, BossDefeatedEvent>(OnBossDefeated);
    }

    private void OnBossDefeated(Entity<BossRewardComponent> ent, ref BossDefeatedEvent args)
    {
        if (args.Participants.Count == 0)
            return;

        // Воскрешённый босс второй раз не платит.
        RemCompDeferred<BossRewardComponent>(ent);

        foreach (var player in args.Participants)
        {
            _tickets.Give(player, ent.Comp.Tickets);
        }

        DropLoot(ent, args.Participants.Count);
        Announce(ent);
    }

    private void DropLoot(Entity<BossRewardComponent> ent, int participants)
    {
        var place = FindLootPlace(ent);

        foreach (var loot in _entityTable.GetSpawns(ent.Comp.Loot))
        {
            SpawnAtPosition(loot, place.Offset(_random.NextVector2(LootScatter)));
        }

        if (ent.Comp.Chest is not { } chest)
            return;

        var chests = (participants + ent.Comp.ParticipantsPerChest - 1) / ent.Comp.ParticipantsPerChest;
        for (var i = 0; i < chests; i++)
        {
            SpawnAtPosition(chest, place.Offset(_random.NextVector2(LootScatter)));
        }
    }

    private void Announce(Entity<BossRewardComponent> ent)
    {
        var xform = Transform(ent);
        if (ent.Comp.Announcement is not { } message || xform.MapUid is not { } map)
            return;

        if (EnsureComp<AnnouncedBossesComponent>(map).Announcements.Add(message))
            _announcement.Announce(xform.MapID, Loc.GetString(message), ent.Comp.AnnouncementSound);
    }

    /// <summary>
    /// Ближайший к телу тайл, до которого можно дойти: летающий босс умирает и над лавой.
    /// </summary>
    private EntityCoordinates FindLootPlace(EntityUid boss)
    {
        var coordinates = Transform(boss).Coordinates;
        if (_transform.GetGrid(coordinates) is not { } gridUid || !_gridQuery.TryComp(gridUid, out var gridComp))
            return coordinates;

        var grid = new Entity<MapGridComponent>(gridUid, gridComp);
        var centre = _map.TileIndicesFor(grid, coordinates);
        for (var radius = 0; radius <= LootSearchRadius; radius++)
        {
            foreach (var tile in TileAttackSystem.GetRing(centre, radius))
            {
                if (IsWalkable(grid, tile))
                    return _map.GridTileToLocal(grid, gridComp, tile);
            }
        }

        return coordinates;
    }

    private bool IsWalkable(Entity<MapGridComponent> grid, Vector2i tile)
    {
        if (!_map.TryGetTile(grid.Comp, tile, out var data) || data.IsEmpty)
            return false;

        foreach (var uid in _map.GetAnchoredEntities(grid, tile))
        {
            if (_stepTriggerQuery.HasComp(uid))
                return false;
        }

        return !_turf.IsTileBlocked(grid, tile, CollisionGroup.MobMask, grid.Comp);
    }
}
