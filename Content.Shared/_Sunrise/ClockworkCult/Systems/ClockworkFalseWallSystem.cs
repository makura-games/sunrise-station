using Content.Shared._Sunrise.ClockworkCult.Components;
using Content.Shared.Doors;
using Content.Shared.Mobs.Components;
using Content.Shared.NPC.Prototypes;
using Content.Shared.NPC.Systems;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;

namespace Content.Shared._Sunrise.ClockworkCult.Systems;

/// <summary>
/// Restricts <see cref="ClockworkFalseWallComponent"/> doors so only cultists and constructs can toggle them,
/// silently ignoring non-cultists and allowing closing over cult structures while still blocking closing on mobs.
/// </summary>
public sealed partial class ClockworkFalseWallSystem : EntitySystem
{
    [Dependency] private NpcFactionSystem _faction = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;

    [Dependency] private EntityQuery<ClockworkCultistComponent> _cultistQuery = default!;
    [Dependency] private EntityQuery<CogscarabComponent> _scarabQuery = default!;
    [Dependency] private EntityQuery<TransformComponent> _xformQuery = default!;
    [Dependency] private EntityQuery<MapGridComponent> _gridQuery = default!;

    private static readonly ProtoId<NpcFactionPrototype> ClockworkFaction = "ClockworkCult";

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<ClockworkFalseWallComponent, BeforeDoorOpenedEvent>(OnBeforeDoorOpened);
        SubscribeLocalEvent<ClockworkFalseWallComponent, BeforeDoorClosedEvent>(OnBeforeDoorClosed);
    }

    private void OnBeforeDoorOpened(Entity<ClockworkFalseWallComponent> ent, ref BeforeDoorOpenedEvent args)
    {
        if (args.User is not { } user || !IsClockworkMember(user))
            args.Cancel();
    }

    private void OnBeforeDoorClosed(Entity<ClockworkFalseWallComponent> ent, ref BeforeDoorClosedEvent args)
    {
        // На этапе частичного закрытия OnPartialClose вызывает CanClose без пользователя — не отменяем такое завершение.
        if (!args.Partial && (args.User is not { } user || !IsClockworkMember(user)))
        {
            args.Cancel();
            return;
        }

        // Запрещаем закрывать потайную стену, если на её тайле стоит или лежит моб.
        if (HasMobOnWallTile(ent.Owner))
        {
            args.Cancel();
            return;
        }

        // Разрешаем закрыть потайную стену поверх структур или культовых построек в том же тайле.
        args.PerformCollisionCheck = false;
    }

    private bool HasMobOnWallTile(EntityUid wallUid)
    {
        if (!_xformQuery.TryGetComponent(wallUid, out var xform)
            || xform.GridUid is not { } gridUid
            || !_gridQuery.TryGetComponent(gridUid, out var grid))
        {
            return false;
        }

        var tile = _map.CoordinatesToTile(gridUid, grid, xform.Coordinates);
        var mobs = new HashSet<Entity<MobStateComponent>>();
        _lookup.GetLocalEntitiesIntersecting(
            gridUid,
            tile,
            mobs,
            gridComp: grid,
            flags: LookupFlags.All & ~(LookupFlags.Sensors | LookupFlags.Contained));

        return mobs.Count > 0;
    }

    /// <summary>
    /// Returns whether <paramref name="user"/> belongs to the Clockwork Cult and can operate false brass walls.
    /// </summary>
    public bool IsClockworkMember(EntityUid user)
    {
        return _cultistQuery.HasComponent(user)
            || _scarabQuery.HasComponent(user)
            || _faction.IsMember(user, ClockworkFaction);
    }
}
