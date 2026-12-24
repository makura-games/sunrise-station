using System.Diagnostics.CodeAnalysis;
using Content.Shared._Sunrise.Modsuit.Components.Modules;
using Content.Shared.Examine;
using Content.Shared.Maps;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.Movement.Pulling.Systems;
using Content.Shared.Physics;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.Shared._Sunrise.Modsuit.Systems.Modules;

/// <summary>
/// Скачок владельца костюма в выбранную точку, а без неё — вперёд, на самый дальний свободный тайл.
/// </summary>
public sealed partial class BlinkModsuitModuleSystem : EntitySystem
{
    [Dependency] private ExamineSystemShared _examine = default!;
    [Dependency] private PullingSystem _pulling = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private TurfSystem _turf = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<BlinkModsuitModuleComponent, ModsuitModuleUseAttemptEvent>(OnUseAttempt);
        SubscribeLocalEvent<BlinkModsuitModuleComponent, ModsuitModuleUsedEvent>(OnUsed);
    }

    private void OnUseAttempt(Entity<BlinkModsuitModuleComponent> ent, ref ModsuitModuleUseAttemptEvent args)
    {
        if (TryGetDestination(ent, args.Wearer, args.Target, out _))
            return;

        args.Cancelled = true;
        args.Reason = "modsuit-blink-blocked";
    }

    private void OnUsed(Entity<BlinkModsuitModuleComponent> ent, ref ModsuitModuleUsedEvent args)
    {
        if (!TryGetDestination(ent, args.Wearer, args.Target, out var destination))
            return;

        // Иначе связка из тянущего и того, кого тянут, разорвётся уже на расстоянии.
        if (TryComp<PullerComponent>(args.Wearer, out var puller) && TryComp<PullableComponent>(puller.Pulling, out var pulled))
            _pulling.TryStopPull(puller.Pulling.Value, pulled, args.Wearer);

        if (TryComp<PullableComponent>(args.Wearer, out var pullable))
            _pulling.TryStopPull(args.Wearer, pullable);

        SpawnEffect(ent.Comp.SourceEffect, Transform(args.Wearer).Coordinates);
        _transform.SetCoordinates(args.Wearer, destination.Value);
        SpawnEffect(ent.Comp.TargetEffect, destination.Value);
        args.Handled = true;
    }

    private bool TryGetDestination(
        Entity<BlinkModsuitModuleComponent> ent,
        EntityUid wearer,
        EntityCoordinates? target,
        [NotNullWhen(true)] out EntityCoordinates? destination)
    {
        if (target != null)
            return TryGetTile(ent, wearer, target.Value, out destination);

        var xform = Transform(wearer);
        var direction = xform.LocalRotation.ToWorldVec();

        for (var distance = ent.Comp.Range; distance >= 1f; distance--)
        {
            if (TryGetTile(ent, wearer, xform.Coordinates.Offset(direction * distance), out destination))
                return true;
        }

        destination = null;
        return false;
    }

    private bool TryGetTile(
        Entity<BlinkModsuitModuleComponent> ent,
        EntityUid wearer,
        EntityCoordinates target,
        [NotNullWhen(true)] out EntityCoordinates? destination)
    {
        destination = null;

        if (!_turf.TryGetTileRef(target, out var tile) || _turf.IsTileBlocked(tile.Value, CollisionGroup.MobMask))
            return false;

        var center = _turf.GetTileCenter(tile.Value);
        if (!_examine.InRangeUnOccluded(wearer, center, ent.Comp.Range))
            return false;

        destination = center;
        return true;
    }

    private void SpawnEffect(EntProtoId? effect, EntityCoordinates coordinates)
    {
        if (effect != null)
            PredictedSpawnAtPosition(effect, coordinates);
    }
}
