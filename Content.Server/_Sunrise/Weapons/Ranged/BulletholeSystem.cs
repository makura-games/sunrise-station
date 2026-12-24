using System.Numerics;
using Content.Shared._Sunrise.Weapons.Ranged;
using Content.Shared.Projectiles;
using Content.Shared.Weapons.Hitscan.Events;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using static Content.Shared._Sunrise.Weapons.Ranged.BulletholeComponent;

namespace Content.Server._Sunrise.Weapons.Ranged;

public sealed partial class BulletholeSystem : EntitySystem
{
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private EntityQuery<BulletholeComponent> _bulletholeQuery = default!;
    [Dependency] private EntityQuery<BulletholeGeneratorComponent> _generatorQuery = default!;
    [Dependency] private EntityQuery<ProjectileComponent> _projectileQuery = default!;

    private const float ImpactSpread = 1f;
    private const float ImpactScale = 2f * (GridCenter - ImpactSpread);
    private const ulong AllCells = (1UL << GridCellCount) - 1;
    private static readonly ulong DiagonalCells = CreateDiagonalCells();

    [SubscribeLocalEvent]
    private void OnProjectileHit(Entity<BulletholeGeneratorComponent> ent, ref ProjectileHitEvent args)
    {
        _projectileQuery.TryComp(ent, out var projectile);
        TryApplyBullethole(args.Target, ent, projectile?.Weapon);
    }

    [SubscribeLocalEvent]
    private void OnHitscanHit(Entity<BulletholeGeneratorComponent> ent, ref HitscanRaycastFiredEvent args)
    {
        if (args.Data.HitEntity is not { } target)
            return;

        TryApplyBullethole(target, ent, args.Data.Gun, args.Data.HitPosition);
    }

    private void TryApplyBullethole(
        EntityUid target,
        Entity<BulletholeGeneratorComponent> source,
        EntityUid? weapon,
        Vector2? hitPosition = null)
    {
        if (!_bulletholeQuery.TryComp(target, out var bullethole) || GetMark(source, weapon) is not { } mark)
            return;

        var worldPosition = hitPosition ?? _transform.GetWorldPosition(source);
        var localPosition = Vector2.Transform(worldPosition, _transform.GetInvWorldMatrix(target));
        ApplyBullethole((target, bullethole), mark, localPosition);
    }

    private ProtoId<BulletholeMarkPrototype>? GetMark(Entity<BulletholeGeneratorComponent> source, EntityUid? weapon)
    {
        if (source.Comp.Mark == null)
            return null;

        return _generatorQuery.TryComp(weapon, out var generator) ? generator.Mark : source.Comp.Mark;
    }

    private void ApplyBullethole(
        Entity<BulletholeComponent> wall,
        ProtoId<BulletholeMarkPrototype> mark,
        Vector2 localPosition)
    {
        var appearance = EnsureComp<AppearanceComponent>(wall);
        var impacts = _appearance.TryGetData<BulletholeVisualsData>(wall, BulletholeVisuals.Holes, out var holes, appearance)
            ? new List<BulletholeImpact>(holes.Impacts)
            : new List<BulletholeImpact>();

        // Половина ячеек остаётся свободной, чтобы новому следу всегда нашлось место рядом с попаданием.
        var free = wall.Comp.Diagonal ? DiagonalCells : AllCells;
        if (impacts.Count >= BitOperations.PopCount(free) / 2)
            impacts.RemoveAt(0);

        foreach (var impact in impacts)
        {
            free &= ~(1UL << impact.Cell);
        }

        impacts.Add(new BulletholeImpact(GetNearestCell(free, localPosition), mark));
        _appearance.SetData(wall, BulletholeVisuals.Holes, new BulletholeVisualsData(impacts), appearance);
    }

    private byte GetNearestCell(ulong free, Vector2 localPosition)
    {
        // Столкновение происходит у края тайла. Сдвигаем след внутрь и оставляем место для разброса.
        var spread = _random.NextVector2Box(ImpactSpread, ImpactSpread);
        var point = new Vector2(GridCenter) + localPosition * ImpactScale + spread;
        var bestDistance = float.PositiveInfinity;
        var bestCell = 0;
        for (var i = 0; i < GridCellCount; i++)
        {
            if ((free & (1UL << i)) == 0)
                continue;

            var distance = Vector2.DistanceSquared(point, new Vector2(i % GridSize, i / GridSize));
            if (distance >= bestDistance)
                continue;

            bestDistance = distance;
            bestCell = i;
        }

        return (byte) bestCell;
    }

    private static ulong CreateDiagonalCells()
    {
        var cells = 0UL;
        for (var i = 0; i < GridCellCount; i++)
        {
            if (i % GridSize >= i / GridSize)
                cells |= 1UL << i;
        }

        return cells;
    }
}
