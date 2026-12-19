using System.Numerics;
using Content.Server._Sunrise.ClockworkCult.Heart;
using Content.Server.Singularity.Events;
using Content.Shared.Singularity.Components;
using Robust.Shared.Physics.Events;
using Content.Server._Sunrise.AreaEffects;
using Content.Server._Sunrise.WorldConversion;
using Content.Shared._Sunrise.ClockworkCult.Components;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._Sunrise.ClockworkCult.Ratvar;

/// <summary>Управляет движением Ратвара и расписанием его настроенных в прототипе воздействий.</summary>
public sealed partial class RatvarJusticiarSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedPhysicsSystem _physics = default!;
    [Dependency] private WorldConversionPulseSystem _conversionPulse = default!;
    [Dependency] private AreaEffectSystem _areaEffects = default!;
    [Dependency] private EntityQuery<TransformComponent> _xformQuery = default!;
    [Dependency] private EntityQuery<MapGridComponent> _gridQuery = default!;
    [Dependency] private EntityQuery<PhysicsComponent> _physicsQuery = default!;

    private readonly HashSet<EntityUid> _areaTargetsBuffer = new();

    public override void Initialize()
    {
        base.Initialize();
        UpdatesBefore.Add(typeof(HeartOfRatvarSystem));
        SubscribeLocalEvent<RatvarJusticiarComponent, EventHorizonAttemptConsumeEntityEvent>(OnAttemptConsume);
        SubscribeLocalEvent<RatvarJusticiarComponent, StartCollideEvent>(OnStartCollide);
        SubscribeLocalEvent<RatvarJusticiarComponent, MapInitEvent>(OnMapInit);
    }

    private void OnMapInit(Entity<RatvarJusticiarComponent> entity, ref MapInitEvent args)
    {
        if (entity.Comp.NextConsume == TimeSpan.Zero)
            entity.Comp.NextConsume = _timing.CurTime + entity.Comp.ConsumeInterval;
        if (entity.Comp.NextConversion == TimeSpan.Zero)
            entity.Comp.NextConversion = _timing.CurTime + entity.Comp.ConversionInterval;
    }

    /// <summary>Останавливает движение и импульсы при завершении ритуала.</summary>
    public void SetEnabled(Entity<RatvarJusticiarComponent?> entity, bool enabled)
    {
        if (!Resolve(entity, ref entity.Comp, false))
            return;
        entity.Comp.Enabled = enabled;
        if (!enabled && _physicsQuery.TryComp(entity, out var body))
            _physics.SetLinearVelocity(entity, Vector2.Zero, body: body);
    }

    private void OnAttemptConsume(Entity<RatvarJusticiarComponent> ent, ref EventHorizonAttemptConsumeEntityEvent args)
    {
        args.Cancelled = true;
    }

    private void OnStartCollide(Entity<RatvarJusticiarComponent> ratvar, ref StartCollideEvent args)
    {
        var source = args.OtherEntity;
        if (!ratvar.Comp.Enabled || TerminatingOrDeleted(ratvar) || EntityManager.IsQueuedForDeletion(ratvar) ||
            TerminatingOrDeleted(source) || EntityManager.IsQueuedForDeletion(source) ||
            !TryComp<SingularityComponent>(source, out var singularity) ||
            !TryComp<EventHorizonComponent>(source, out var horizon) || horizon.BeingConsumedByAnotherEventHorizon ||
            horizon.Radius <= 0 || args.OtherFixtureId != horizon.ConsumerFixtureId)
            return;

        if (singularity.Level < ratvar.Comp.ConsumptionLevel)
        {
            QueueDel(source);
            return;
        }

        var fallen = new RatvarConsumedEvent();
        RaiseLocalEvent(ratvar.Owner, ref fallen);
        QueueDel(ratvar.Owner);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<RatvarJusticiarComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var comp, out var xform))
        {
            if (!comp.Enabled || Paused(uid) || TerminatingOrDeleted(uid) || EntityManager.IsQueuedForDeletion(uid))
                continue;
            comp.DesiredDirection = GetRatvarNavigationDirection(uid, xform, comp.CurrentDirection, comp);
            var direction = Vector2.Lerp(comp.CurrentDirection, comp.DesiredDirection,
                Math.Clamp(frameTime * comp.DirectionBlendRate, 0, 1));
            if (direction.LengthSquared() < 0.0001f)
                direction = comp.DesiredDirection;
            else if (comp.DesiredDirection != Vector2.Zero)
                direction = Vector2.Normalize(direction);
            comp.CurrentDirection = direction;
            if (_physicsQuery.TryComp(uid, out var physics))
                _physics.SetLinearVelocity(uid, direction * comp.MoveSpeed, body: physics);

            if (now >= comp.NextMesmerize)
            {
                comp.NextMesmerize = now + comp.MesmerizeInterval;
                _areaEffects.ApplyInRange(xform.Coordinates, comp.MesmerizeTargets, comp.MesmerizeEffects, uid, buffer: _areaTargetsBuffer);
                _areaTargetsBuffer.Clear();
            }
            if (now >= comp.NextConsume)
            {
                comp.NextConsume = now + comp.ConsumeInterval;
                _areaEffects.ApplyInRange(xform.Coordinates, comp.ConsumeTargets, comp.ConsumeEffects, uid, buffer: _areaTargetsBuffer);
                _areaTargetsBuffer.Clear();
            }
            if (now < comp.NextConversion)
                continue;
            comp.NextConversion = now + comp.ConversionInterval;
            _conversionPulse.TryPulse((uid, null), comp.ConversionRadius, comp.ConversionMap);
            _areaEffects.TryPulse((uid, null), comp.ConversionRadius);
        }
    }
}

/// <summary>Сингулярность шестого уровня поглотила Ратвара в игре.</summary>
[ByRefEvent]
public readonly record struct RatvarConsumedEvent;
