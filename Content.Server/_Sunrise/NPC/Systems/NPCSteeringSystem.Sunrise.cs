using System.Numerics;
using Content.Server.Gravity;
using Content.Server.NPC.Components;
using Content.Shared.Movement.Components;
using Content.Shared.NPC.Components;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;

// ReSharper disable once CheckNamespace
namespace Content.Server.NPC.Systems;

public sealed partial class NPCSteeringSystem
{
    [Dependency] private GravitySystem _gravity = default!;

    private readonly List<(EntityUid Uid, NPCSteeringComponent Steering, InputMoverComponent Mover, TransformComponent Xform)> _steeringBuffer = new();

    /// <summary>
    /// Объединяет уклонение от статических препятствий и разделение дружественных NPC в один пространственный запрос.
    /// </summary>
    private void AvoidObstaclesAndSeparate(
        EntityUid uid,
        Angle offsetRot,
        Vector2 worldPos,
        float agentRadius,
        int layer,
        int mask,
        PhysicsComponent body,
        TransformComponent xform,
        Span<float> danger)
    {
        const float objectRadius = 0.25f;
        var detectionRadius = MathF.Max(0.35f, agentRadius + objectRadius);
        var ourVelocity = body.LinearVelocity;
        var canSeparate = ourVelocity != Vector2.Zero;
        NpcFactionMemberComponent? ourFaction = null;
        if (canSeparate)
            _factionQuery.TryGetComponent(uid, out ourFaction);

        var ents = _entSetPool.Get();
        _lookup.GetEntitiesInRange(uid, detectionRadius, ents, LookupFlags.Dynamic | LookupFlags.Static | LookupFlags.Approximate);

        foreach (var ent in ents)
        {
            if (!_physicsQuery.TryGetComponent(ent, out var otherBody) ||
                !otherBody.Hard ||
                !otherBody.CanCollide ||
                (mask & otherBody.CollisionLayer) == 0x0 &&
                (layer & otherBody.CollisionMask) == 0x0)
            {
                continue;
            }

            var doStaticAvoid = otherBody.BodyType != BodyType.KinematicController;
            var doSeparation = canSeparate &&
                               otherBody.BodyType != BodyType.Static &&
                               _factionQuery.TryGetComponent(ent, out var otherFaction) &&
                               _npcFaction.IsEntityFriendly((uid, ourFaction), (ent, otherFaction)) &&
                               Vector2.Dot(otherBody.LinearVelocity, ourVelocity) > 0f;

            if (!doStaticAvoid && !doSeparation)
                continue;

            var xformB = _xformQuery.GetComponent(ent);
            if (!_physics.TryGetNearest(uid, ent, out var pointA, out var pointB, out var distance, xform, xformB))
                continue;

            if (distance > detectionRadius)
                continue;

            var baseDir = distance == 0f
                ? _transform.GetWorldPosition(xformB) - worldPos
                : pointB - pointA;

            if (doStaticAvoid && baseDir != Vector2.Zero)
            {
                var weight = distance == 0f ? 1f : (detectionRadius - distance) / detectionRadius;
                var norm = offsetRot.RotateVec(baseDir).Normalized();

                for (var i = 0; i < InterestDirections; i++)
                {
                    var dot = Vector2.Dot(norm, Directions[i]);
                    danger[i] = MathF.Max(dot * weight, danger[i]);
                }
            }

            if (doSeparation)
            {
                var sepDir = baseDir;
                if (distance == 0f && sepDir == Vector2.Zero)
                    sepDir = _random.NextAngle().ToVec();

                if (sepDir != Vector2.Zero)
                {
                    var weight = (distance == 0f ? 1f : distance / detectionRadius) * 0.25f;
                    var norm = offsetRot.RotateVec(sepDir).Normalized();

                    for (var i = 0; i < InterestDirections; i++)
                    {
                        var dot = Vector2.Dot(norm, Directions[i]);
                        danger[i] = MathF.Max(dot * weight, danger[i]);
                    }
                }
            }
        }

        _entSetPool.Return(ents);
    }

    private float GetAcceleration(Entity<MovementSpeedModifierComponent?> ent, bool weightless)
    {
        if (!Resolve(ent, ref ent.Comp, false))
            return weightless ? MovementSpeedModifierComponent.DefaultWeightlessAcceleration : MovementSpeedModifierComponent.DefaultAcceleration;

        return weightless ? ent.Comp.WeightlessAcceleration : ent.Comp.Acceleration;
    }

    private float GetFriction(Entity<MovementSpeedModifierComponent?> ent, bool weightless)
    {
        if (!Resolve(ent, ref ent.Comp, false))
            return weightless ? MovementSpeedModifierComponent.DefaultWeightlessFriction : MovementSpeedModifierComponent.DefaultFriction;

        return weightless ? ent.Comp.WeightlessFriction : ent.Comp.Friction;
    }

    /// <summary>
    /// Определяет направление движения с учётом торможения и коррекции тангенциальной скорости.
    /// </summary>
    private void ApplySunriseMovement(
        Span<float> interest,
        Angle offsetRot,
        Vector2 direction,
        PhysicsComponent body,
        NPCSteeringComponent steering,
        float acceleration,
        float friction,
        float moveSpeed,
        float frameTime,
        bool finalInRange,
        bool velocityHigh,
        ref float moveMultiplier)
    {
        var velLen = body.LinearVelocity.Length();
        var haveToBrake = finalInRange && velocityHigh;

        var realAccel = acceleration * moveSpeed;
        var frameAccel = realAccel * frameTime;

        // Вычисляем тангенциальную скорость.
        var normVel = direction * Vector2.Dot(body.LinearVelocity, direction) / direction.LengthSquared();
        var tgVel = body.LinearVelocity - normVel;

        var moveType = SunriseMovementType.MovingToTarget;

        // Тормозим, если достигли конечной точки, но ещё не остановились.
        if (haveToBrake)
        {
            // Расстояние до снижения скорости до нужного значения.
            var brakePath = (velLen - steering.InRangeMaxSpeed ?? 0f) / friction;
            var hardBrake = brakePath > MathF.Min(0.5f, steering.Range);

            moveType = hardBrake ? SunriseMovementType.Braking : SunriseMovementType.Coasting;
        }
        else
        {
            const float circlingTolerance = 0.5f;

            var dirLen = direction.Length();
            var arrived = dirLen <= steering.Range;
            var tangentialBrake = !arrived && realAccel * circlingTolerance < tgVel.LengthSquared() / dirLen;

            moveType = tangentialBrake ? SunriseMovementType.BrakingTangential : SunriseMovementType.MovingToTarget;
        }

        switch (moveType)
        {
            case SunriseMovementType.MovingToTarget:
                moveMultiplier = 1f;
                ApplySeek(interest, offsetRot.RotateVec(direction.Normalized()), 1f);
                break;
            case SunriseMovementType.Braking:
                if (velLen > 0f)
                {
                    var cvel = body.LinearVelocity;
                    _mover.Friction(0f, frameTime, friction, ref cvel);
                    moveMultiplier = MapValue(cvel.Length(), 0f, frameAccel);
                    ApplySeek(interest, -offsetRot.RotateVec(body.LinearVelocity / velLen), 1f);
                }
                break;
            case SunriseMovementType.BrakingTangential:
                if (velLen > 0f)
                {
                    moveMultiplier = MapValue(tgVel.Length(), 0f, frameAccel);
                    ApplySeek(interest, -offsetRot.RotateVec(tgVel.Normalized()), tgVel.Length() / velLen);
                }
                break;
            case SunriseMovementType.Coasting:
                moveMultiplier = 0f;
                break;
        }
    }

    private enum SunriseMovementType
    {
        MovingToTarget,
        Braking,
        BrakingTangential,
        Coasting,
    }
}
