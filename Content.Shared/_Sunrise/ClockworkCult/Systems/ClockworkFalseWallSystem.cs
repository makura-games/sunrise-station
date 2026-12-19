using Content.Shared._Sunrise.ClockworkCult.Components;
using Content.Shared._Sunrise.Doors;
using Content.Shared._Sunrise.Interaction;
using Content.Shared.Doors;
using Content.Shared.Examine;
using Content.Shared.Mobs.Components;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;

namespace Content.Shared._Sunrise.ClockworkCult.Systems;

/// <summary>
/// Управляет закреплением и закрытием <see cref="ClockworkFalseWallComponent"/>.
/// Для замаскированной стены показывает подсказку и отключает стук при нажатии допущенным пользователем.
/// </summary>
public sealed partial class ClockworkFalseWallSystem : EntitySystem
{
    [Dependency] private SharedCultDoorSystem _cultDoor = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;

    [Dependency] private EntityQuery<TransformComponent> _xformQuery = default!;
    [Dependency] private EntityQuery<MapGridComponent> _gridQuery = default!;

    private readonly HashSet<Entity<MobStateComponent>> _mobLookupBuffer = new();

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<ClockworkFalseWallComponent, ComponentStartup>(OnStartup);
        SubscribeLocalEvent<ClockworkFalseWallComponent, ExaminedEvent>(OnExamined);
        SubscribeLocalEvent<ClockworkFalseWallComponent, BeforeDoorClosedEvent>(OnBeforeDoorClosed);
        SubscribeLocalEvent<ClockworkFalseWallComponent, InteractionPopupAttemptEvent>(OnInteractionPopupAttempt);
    }

    private void OnStartup(Entity<ClockworkFalseWallComponent> ent, ref ComponentStartup args)
    {
        // Фальшивая стена всегда должна быть закреплена на сетке, чтобы не выдавать себя при осмотре
        if (_xformQuery.TryGetComponent(ent.Owner, out var xform) && xform.GridUid != null && !xform.Anchored)
            _transform.AnchorEntity(ent.Owner, xform);
    }

    private void OnExamined(Entity<ClockworkFalseWallComponent> ent, ref ExaminedEvent args)
    {
        if (!args.IsInDetailsRange
            || !TryComp<CultDoorComponent>(ent, out var cultDoor)
            || !_cultDoor.IsAllowed((ent.Owner, cultDoor), args.Examiner))
            return;

        args.PushMarkup(Loc.GetString("clockwork-false-wall-examined"));
    }

    private void OnInteractionPopupAttempt(Entity<ClockworkFalseWallComponent> ent, ref InteractionPopupAttemptEvent args)
    {
        if (TryComp<CultDoorComponent>(ent, out var cultDoor) && _cultDoor.IsAllowed((ent.Owner, cultDoor), args.User))
            args.Cancelled = true;
    }

    private void OnBeforeDoorClosed(Entity<ClockworkFalseWallComponent> ent, ref BeforeDoorClosedEvent args)
    {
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
        _mobLookupBuffer.Clear();
        _lookup.GetLocalEntitiesIntersecting(
            gridUid,
            tile,
            _mobLookupBuffer,
            gridComp: grid,
            flags: LookupFlags.All & ~(LookupFlags.Sensors | LookupFlags.Contained));

        return _mobLookupBuffer.Count > 0;
    }

}
