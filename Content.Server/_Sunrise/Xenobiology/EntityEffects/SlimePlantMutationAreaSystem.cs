using Content.Shared.Botany.Components;
using Content.Shared.Botany.Systems;
using Content.Shared.EntityEffects;
using Content.Shared.Physics;
using Content.Shared._Sunrise.Xenobiology.EntityEffects;

namespace Content.Server._Sunrise.Xenobiology.EntityEffects;

public sealed partial class SlimePlantMutationAreaSystem : EntityEffectSystem<TransformComponent, SunriseSlimePlantMutationArea>
{
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private PlantHolderSystem _plantHolder = default!;
    [Dependency] private PlantMutationSystem _plantMutation = default!;

    protected override void Effect(Entity<TransformComponent> entity, ref EntityEffectEvent<SunriseSlimePlantMutationArea> args)
    {
        var severity = Math.Max(0f, args.Scale);
        if (severity <= 0f)
            return;

        foreach (var plant in _lookup.GetEntitiesInRange<PlantComponent>(Transform(entity).Coordinates, args.Effect.Range))
        {
            if (_plantHolder.IsDead(plant.Owner))
                continue;

            _plantMutation.CheckRandomMutations(plant.AsNullable(), args.Effect.MutationTable, severity);
        }
    }
}
