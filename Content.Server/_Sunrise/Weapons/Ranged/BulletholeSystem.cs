using System.Numerics;
using Content.Shared._Sunrise.Weapons.Ranged;
using Content.Shared.Projectiles;
using Content.Shared.Weapons.Hitscan.Events;
using Robust.Shared.Random;
using static Content.Shared._Sunrise.Weapons.Ranged.BulletholeComponent;

namespace Content.Server._Sunrise.Weapons.Ranged;

public sealed partial class BulletholeSystem : EntitySystem
{
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private EntityQuery<BulletholeComponent> _bulletholeQuery = default!;

    private const int MaxBulletholeCount = 24;
    private const float ImpactSpread = 1f;
    private const float ImpactScale = 2f * (GridCenter - ImpactSpread);

    [SubscribeLocalEvent]
    private void OnProjectileHit(Entity<BulletholeGeneratorComponent> ent, ref ProjectileHitEvent args)
    {
        TryApplyBullethole(args.Target, ent);
    }

    [SubscribeLocalEvent]
    private void OnHitscanHit(Entity<BulletholeGeneratorComponent> ent, ref HitscanRaycastFiredEvent args)
    {
        if (args.Data.HitEntity is not { } target)
            return;

        TryApplyBullethole(target, ent, args.Data.HitPosition);
    }

    private void TryApplyBullethole(EntityUid target, EntityUid source, Vector2? hitPosition = null)
    {
        if (!_bulletholeQuery.HasComp(target))
            return;

        var appearance = EnsureComp<AppearanceComponent>(target);
        if (!CanApplyBullethole((target, appearance), out var occupied))
            return;

        var worldPosition = hitPosition ?? _transform.GetWorldPosition(source);
        var localPosition = Vector2.Transform(worldPosition, _transform.GetInvWorldMatrix(target));
        ApplyBullethole((target, appearance), occupied, localPosition);
    }

    private bool CanApplyBullethole(Entity<AppearanceComponent> wall, out ulong occupied)
    {
        _appearance.TryGetData(wall, BulletholeVisuals.OccupiedCells, out occupied, wall.Comp);
        return BitOperations.PopCount(occupied) < MaxBulletholeCount;
    }

    private void ApplyBullethole(Entity<AppearanceComponent> wall, ulong occupied, Vector2 localPosition)
    {
        // Столкновение происходит у края тайла. Сдвигаем след внутрь и оставляем место для разброса.
        var spread = _random.NextVector2Box(ImpactSpread, ImpactSpread);
        var point = new Vector2(GridCenter) + localPosition * ImpactScale + spread;
        var bestDistance = float.PositiveInfinity;
        var bestCell = 0;
        for (var i = 0; i < GridCellCount; i++)
        {
            if ((occupied & (1UL << i)) != 0)
                continue;

            var distance = Vector2.DistanceSquared(point, new Vector2(i % GridSize, i / GridSize));
            if (distance >= bestDistance)
                continue;

            bestDistance = distance;
            bestCell = i;
        }

        _appearance.SetData(wall, BulletholeVisuals.OccupiedCells, occupied | (1UL << bestCell), wall.Comp);
    }
}
