using Content.Shared._Sunrise.ClockworkCult.Components;
using Content.Shared.Doors;
using Content.Shared.Examine;
using Content.Shared.Mobs.Components;
using Content.Shared.NPC.Prototypes;
using Content.Shared.NPC.Systems;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;

namespace Content.Shared._Sunrise.ClockworkCult.Systems;

/// <summary>
/// Ограничивает управление дверями <see cref="ClockworkFalseWallComponent"/> культистами и конструктами,
/// скрывает подсказки при осмотре от неправедников и разрешает закрытие поверх культовых конструкций.
/// </summary>
public sealed partial class ClockworkFalseWallSystem : EntitySystem
{
    [Dependency] private NpcFactionSystem _faction = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;

    [Dependency] private EntityQuery<ClockworkCultistComponent> _cultistQuery = default!;
    [Dependency] private EntityQuery<CogscarabComponent> _scarabQuery = default!;
    [Dependency] private EntityQuery<TransformComponent> _xformQuery = default!;
    [Dependency] private EntityQuery<MapGridComponent> _gridQuery = default!;

    private static readonly ProtoId<NpcFactionPrototype> ClockworkFaction = ClockworkCultistComponent.DefaultClockworkFactionId;

    private readonly HashSet<Entity<MobStateComponent>> _mobLookupBuffer = new();

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<ClockworkFalseWallComponent, ComponentStartup>(OnStartup);
        SubscribeLocalEvent<ClockworkFalseWallComponent, ExaminedEvent>(OnExamined);
        SubscribeLocalEvent<ClockworkFalseWallComponent, BeforeDoorOpenedEvent>(OnBeforeDoorOpened);
        SubscribeLocalEvent<ClockworkFalseWallComponent, BeforeDoorClosedEvent>(OnBeforeDoorClosed);
    }

    private void OnStartup(Entity<ClockworkFalseWallComponent> ent, ref ComponentStartup args)
    {
        // Фальшивая стена всегда должна быть закреплена на сетке, чтобы не выдавать себя при осмотре
        if (_xformQuery.TryGetComponent(ent.Owner, out var xform) && xform.GridUid != null && !xform.Anchored)
            _transform.AnchorEntity(ent.Owner, xform);
    }

    private void OnExamined(Entity<ClockworkFalseWallComponent> ent, ref ExaminedEvent args)
    {
        if (!args.IsInDetailsRange || !IsClockworkMember(args.Examiner))
            return;

        args.PushMarkup(Loc.GetString("clockwork-false-wall-examined"));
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
        _mobLookupBuffer.Clear();
        _lookup.GetLocalEntitiesIntersecting(
            gridUid,
            tile,
            _mobLookupBuffer,
            gridComp: grid,
            flags: LookupFlags.All & ~(LookupFlags.Sensors | LookupFlags.Contained));

        return _mobLookupBuffer.Count > 0;
    }

    /// <summary>
    /// Проверяет принадлежность <paramref name="user"/> к Заводному культу и право управления ложной стеной.
    /// </summary>
    public bool IsClockworkMember(EntityUid user)
    {
        return _cultistQuery.HasComponent(user)
            || _scarabQuery.HasComponent(user)
            || _faction.IsMember(user, ClockworkFaction);
    }
}
