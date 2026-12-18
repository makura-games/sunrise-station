using Content.Shared._Sunrise.Xenobiology.EntityEffects;
using Content.Shared.EntityEffects;
using Content.Shared.Interaction;
using Content.Shared.Mobs.Components;
using Content.Shared.Stealth;
using Content.Shared.Stealth.Components;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._Sunrise.Xenobiology.EntityEffects;

[RegisterComponent, AutoGenerateComponentPause]
public sealed partial class SlimeCloakedComponent : Component
{
    [AutoPausedField]
    public TimeSpan Expires;
}

public sealed partial class SlimeCloakSystem : EntityEffectSystem<TransformComponent, SlimeCloak>
{
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private SharedStealthSystem _stealth = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private IGameTiming _timing = default!;

    protected override void Effect(Entity<TransformComponent> entity, ref EntityEffectEvent<SlimeCloak> args)
    {
        var effect = args.Effect;
        if (effect.Range <= 0)
        {
            if (HasComp<MobStateComponent>(entity))
                TryCloak(entity, effect);
            return;
        }

        foreach (var target in _lookup.GetEntitiesInRange<MobStateComponent>(entity.Comp.Coordinates, effect.Range))
        {
            if (_interaction.InRangeUnobstructed(entity.Owner, target.Owner, range: effect.Range))
                TryCloak(target.Owner, effect);
        }
    }

    private void TryCloak(EntityUid target, SlimeCloak effect)
    {
        if (!_random.Prob(effect.Chance))
            return;

        if (!TryComp<SlimeCloakedComponent>(target, out var cloak))
        {
            if (HasComp<StealthComponent>(target))
                return;

            cloak = EnsureComp<SlimeCloakedComponent>(target);
            _stealth.SetVisibility(target, -1, EnsureComp<StealthComponent>(target));
        }

        var end = _timing.CurTime + effect.Duration;
        if (end > cloak.Expires)
            cloak.Expires = end;
    }

    public override void Update(float frameTime)
    {
        var query = EntityQueryEnumerator<SlimeCloakedComponent>();
        while (query.MoveNext(out var uid, out var cloak))
        {
            if (cloak.Expires > _timing.CurTime)
                continue;

            RemCompDeferred<StealthComponent>(uid);
            RemCompDeferred<SlimeCloakedComponent>(uid);
        }
    }
}
