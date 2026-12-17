using Content.Shared.Emp;
using Content.Shared.EntityEffects;
using Robust.Shared.Prototypes;

namespace Content.Shared._Sunrise.EntityEffects.Effects.Transform;

/// <summary>Применяет ЭМИ к одной сущности с заданной энергией и длительностью.</summary>
/// <inheritdoc cref="EntityEffectSystem{T,TEffect}"/>
public sealed partial class SunriseEmpTargetEntityEffectSystem : EntityEffectSystem<MetaDataComponent, SunriseEmpTarget>
{
    [Dependency] private SharedEmpSystem _emp = default!;

    protected override void Effect(Entity<MetaDataComponent> entity, ref EntityEffectEvent<SunriseEmpTarget> args)
    {
        _emp.TryEmpEffects(entity.Owner, args.Effect.Energy * args.Scale, args.Effect.Duration, args.User);
    }
}

/// <inheritdoc cref="EntityEffect"/>
public sealed partial class SunriseEmpTarget : EntityEffectBase<SunriseEmpTarget>
{
    [DataField]
    public float Energy = 50000;

    [DataField]
    public TimeSpan Duration = TimeSpan.FromSeconds(15);

    /// <summary>Затрагивает цель и её содержимое, включая батареи и надетые устройства.</summary>
    public static SunriseContentsEffect WithContents(float energy, TimeSpan duration)
    {
        return new SunriseContentsEffect
        {
            Effects = [new SunriseEmpTarget { Energy = energy, Duration = duration }],
        };
    }
}
