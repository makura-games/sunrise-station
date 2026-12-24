using Content.Server.Body.Components;
using Content.Server.Body.Systems;
using Content.Shared.Light.Components;
using Content.Shared.Light.EntitySystems;
using Robust.Shared.Map.Components;

namespace Content.Server._Sunrise.LifeSupport;

/// <summary>
/// Подменяет вдыхаемый воздух рядом с <see cref="LifeSupportComponent"/>.
/// </summary>
public sealed partial class LifeSupportSystem : EntitySystem
{
    [Dependency] private SharedRoofSystem _roof = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    [Dependency] private EntityQuery<MapGridComponent> _gridQuery = default!;
    [Dependency] private EntityQuery<RoofComponent> _roofQuery = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<RespiratorComponent, InhaleLocationEvent>(OnInhale);
    }

    private void OnInhale(Entity<RespiratorComponent> ent, ref InhaleLocationEvent args)
    {
        // Баллон, капсула или шкаф важнее воздуха вокруг.
        if (args.Gas != null)
            return;

        var xform = Transform(ent);
        if (xform.GridUid is not { } ground || ground != xform.MapUid ||
            !_gridQuery.TryComp(ground, out var grid) ||
            !_roofQuery.TryComp(ground, out var roof) ||
            !_roof.IsRooved((ground, grid, roof), _transform.GetGridOrMapTilePosition(ent, xform)))
        {
            return;
        }

        var position = _transform.GetWorldPosition(xform);
        var query = EntityQueryEnumerator<LifeSupportComponent, TransformComponent>();
        while (query.MoveNext(out _, out var support, out var supportXform))
        {
            if (supportXform.GridUid != ground ||
                (_transform.GetWorldPosition(supportXform) - position).Length() > support.Range)
            {
                continue;
            }

            args.Gas = support.Air;
            return;
        }
    }
}
