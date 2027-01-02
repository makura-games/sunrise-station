using System.Numerics;
using Content.Shared._Sunrise.Combat;
using Content.Shared._Sunrise.Combat.MartialArts.Effects;
using Content.Shared._Sunrise.Combat.MartialArts.Components;
using Content.Shared._Sunrise.Combat.MartialArts.Events;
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
        if (args.User is { } user && TryComp<PullableComponent>(target.Owner, out var pulled)
            && pulled.Puller is { } holder && (holder == user || args.Effect.AnyHolder))
            _pull.TryStopPull(target.Owner, pulled, holder);
    }
}

public sealed partial class MartialThrowSystem : EntityEffectSystem<PullableComponent, MartialThrow>
{
    [Dependency] private SharedGrabSystem _grab = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<MartialKnowledgeComponent, MartialMoveMatchedEvent>(OnMoveMatched);
    }

    // EntityEffects проверяет условия эффекта, но не сообщает об отказе системы захватов.
    private void OnMoveMatched(Entity<MartialKnowledgeComponent> ent, ref MartialMoveMatchedEvent args)
    {
        if (!args.Succeeded)
            return;

        var target = args.Context.Target ?? ent.Owner;
        foreach (var effect in args.Move.Effects)
        {
            var allowed = effect switch
            {
                MartialThrow toss => _grab.CanCombatThrow(ent.Owner, target, Direction(ent.Owner, target, toss),
                    Settings(toss), out _),
                MartialSetGrabStage tighten => _grab.CanTightenGrab(ent.Owner, target, tighten.Stage),
                MartialReleaseGrab { Optional: false } release => HasComp<SunriseGrabbedComponent>(target)
                    && TryComp<PullableComponent>(target, out var pulled) && pulled.Puller is { } holder
                    && (holder == ent.Owner || release.AnyHolder),
                _ => true,
            };

            if (!allowed)
            {
                args.Succeeded = false;
                return;
            }
        }
    }

    protected override void Effect(Entity<PullableComponent> target, ref EntityEffectEvent<MartialThrow> args)
    {
        if (args.User is not { } user || TerminatingOrDeleted(user))
            return;

        _grab.TryCombatThrow(user, target.Owner, Direction(user, target.Owner, args.Effect), Settings(args.Effect));
    }

    private Vector2 Direction(EntityUid user, EntityUid target, MartialThrow effect)
    {
        var direction = _transform.GetWorldPosition(target) - _transform.GetWorldPosition(user);
        if (effect.AlongFacing || direction.LengthSquared() < 0.0001f)
            direction = _transform.GetWorldRotation(user).ToWorldVec();

        return direction.Normalized() * effect.Distance;
    }

    private static SunriseCombatThrowSettings Settings(MartialThrow effect)
        => new(effect.Distance, effect.Speed, effect.RequireGrab, effect.ScaleByMass);
}
