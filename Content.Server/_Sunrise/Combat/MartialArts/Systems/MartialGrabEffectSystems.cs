using System.Numerics;
using Content.Shared._Sunrise.Combat;
using Content.Shared._Sunrise.Combat.MartialArts.Effects;
using Content.Shared.EntityEffects;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.Movement.Pulling.Systems;

namespace Content.Server._Sunrise.Combat.MartialArts.Systems;

public sealed partial class MartialSetGrabStageSystem : EntityEffectSystem<SunriseGrabbedComponent, MartialSetGrabStage>
{
    [Dependency] private SharedGrabSystem _grab = default!;

    protected override void Effect(Entity<SunriseGrabbedComponent> target, ref EntityEffectEvent<MartialSetGrabStage> args)
    {
        if (args.User is { } user)
            _grab.TryTightenGrab(user, target.Owner, args.Effect.Stage);
    }
}

public sealed partial class MartialReleaseGrabSystem : EntityEffectSystem<SunriseGrabbedComponent, MartialReleaseGrab>
{
    [Dependency] private PullingSystem _pull = default!;

    protected override void Effect(Entity<SunriseGrabbedComponent> target, ref EntityEffectEvent<MartialReleaseGrab> args)
    {
        if (args.User is { } user && TryComp<PullableComponent>(target.Owner, out var pulled) && pulled.Puller == user)
            _pull.TryStopPull(target.Owner, pulled, user);
    }
}

public sealed partial class MartialThrowSystem : EntityEffectSystem<PullableComponent, MartialThrow>
{
    [Dependency] private SharedGrabSystem _grab = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    protected override void Effect(Entity<PullableComponent> target, ref EntityEffectEvent<MartialThrow> args)
    {
        if (args.User is not { } user || TerminatingOrDeleted(user))
            return;

        var effect = args.Effect;
        var direction = _transform.GetWorldPosition(target.Owner) - _transform.GetWorldPosition(user);
        if (effect.AlongFacing || direction.LengthSquared() < 0.0001f)
            direction = _transform.GetWorldRotation(user).ToWorldVec();

        _grab.TryCombatThrow(user, target.Owner, direction.Normalized() * effect.Distance,
            new(effect.Distance, effect.Speed, effect.RequireGrab, effect.ScaleByMass));
    }
}
