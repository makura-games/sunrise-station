using Content.Shared._Sunrise.Effects;
using Content.Shared.EntityEffects;
using Robust.Shared.Prototypes;

namespace Content.Shared._Sunrise.EntityEffects.Effects.Transform;

/// <summary>Создаёт визуальную ЭМИ-волну вокруг цели без повторного воздействия на электронику.</summary>
/// <inheritdoc cref="EntityEffectSystem{T,TEffect}"/>
public sealed partial class SunriseEmpWaveEntityEffectSystem : EntityEffectSystem<TransformComponent, SunriseEmpWave>
{
    [Dependency] private SharedSunriseExpandingWaveSystem _wave = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    protected override void Effect(Entity<TransformComponent> entity, ref EntityEffectEvent<SunriseEmpWave> args)
    {
        _wave.SpawnEmpWave(_transform.GetMapCoordinates(entity), args.Effect.Radius * args.Scale);
    }
}

/// <inheritdoc cref="EntityEffect"/>
public sealed partial class SunriseEmpWave : EntityEffectBase<SunriseEmpWave>
{
    [DataField]
    public float Radius = 1;

}
