using Content.Shared.EntityEffects;

namespace Content.Shared._Sunrise.EntityEffects.Effects;

/// <summary>Настраивает последствия успешного обращения и отказа; само обращение выполняет профильная система.</summary>
public abstract partial class ConversionEntityEffect<T> : EntityEffectBase<T> where T : ConversionEntityEffect<T>
{
    [DataField] public EntityEffect[] SuccessEffects = [];
    [DataField] public EntityEffect[] FailureEffects = [];
}

/// <summary>Применяет общие цепочки эффектов после попытки обращения.</summary>
public abstract partial class ConversionEntityEffectSystem<TComponent, TEffect> : EntityEffectSystem<TComponent, TEffect>
    where TComponent : Component
    where TEffect : ConversionEntityEffect<TEffect>
{
    [Dependency] private SharedEntityEffectsSystem _effects = default!;

    protected sealed override void Effect(Entity<TComponent> entity, ref EntityEffectEvent<TEffect> args)
    {
        var success = TryConvert(entity, args.Effect, args.User);
        _effects.TryApplyEffects(entity, success ? args.Effect.SuccessEffects : args.Effect.FailureEffects,
            args.Scale, args.User);
    }

    protected abstract bool TryConvert(Entity<TComponent> entity, TEffect effect, EntityUid? user);
}
