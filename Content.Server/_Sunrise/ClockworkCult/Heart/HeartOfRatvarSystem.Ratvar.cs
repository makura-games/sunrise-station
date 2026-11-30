using System.Numerics;
using Content.Shared._Sunrise.ClockworkCult.Components;
using Content.Shared.Chat;
using Content.Shared.Humanoid;
using Content.Shared.Mobs.Components;
using Content.Shared.Popups;
using Robust.Shared.Map.Components;

namespace Content.Server._Sunrise.ClockworkCult.Heart;

public sealed partial class HeartOfRatvarSystem
{
    private void OnRatvarMapInit(Entity<RatvarJusticiarComponent> ent, ref MapInitEvent args)
    {
        var curTime = _timing.CurTime;
        if (ent.Comp.NextConsume == TimeSpan.Zero)
            ent.Comp.NextConsume = curTime + ent.Comp.ConsumeInterval;

        if (ent.Comp.NextConversion == TimeSpan.Zero)
            ent.Comp.NextConversion = curTime + ent.Comp.ConversionInterval;
    }

    private void UpdateRatvarJusticiars(TimeSpan curTime, float frameTime)
    {
        var query = EntityQueryEnumerator<RatvarJusticiarComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var comp, out var xform))
        {
            if (Paused(uid) || IsRitualUnavailable(uid))
                continue;

            if (curTime >= comp.NextDirectionChange || comp.CurrentDirection.LengthSquared() < 0.01f)
            {
                comp.NextDirectionChange = curTime + TimeSpan.FromSeconds(comp.DirectionChangeInterval.TotalSeconds * _random.NextFloat(comp.DirectionIntervalMinMultiplier, comp.DirectionIntervalMaxMultiplier));
                comp.DesiredDirection = ChooseRatvarDirection(uid, xform, comp.CurrentDirection, comp);
            }

            var blend = Math.Clamp(frameTime * comp.DirectionBlendRate, 0f, 1f);
            var smoothedDir = Vector2.Lerp(comp.CurrentDirection, comp.DesiredDirection, blend);
            if (smoothedDir.LengthSquared() < 0.0001f)
                smoothedDir = comp.DesiredDirection;
            else
                smoothedDir = Vector2.Normalize(smoothedDir);

            comp.CurrentDirection = smoothedDir;
            if (_physicsQuery.TryGetComponent(uid, out var physics))
                _physics.SetLinearVelocity(uid, smoothedDir * comp.MoveSpeed, body: physics);

            if (curTime >= comp.NextMesmerize)
            {
                comp.NextMesmerize = curTime + comp.MesmerizeInterval;
                UpdateRatvarMesmerize(uid, comp, xform);
            }

            if (curTime >= comp.NextConsume)
            {
                comp.NextConsume = curTime + comp.ConsumeInterval;
                UpdateRatvarConsume(uid, comp, xform);
            }

            if (curTime < comp.NextConversion)
                continue;

            comp.NextConversion = curTime + comp.ConversionInterval;
            _worldConversion.ConvertArea(xform.Coordinates, comp.ConversionRadius, comp.ConversionMap);

            HealCultistsInRange(xform.Coordinates, comp.ConversionRadius, comp.BasicPulseHealDamage, healAnimals: true);
        }
    }

    /// <summary>
    /// Оглушает живых не-культистов в прямой видимости в радиусе действия взгляда Ратвара.
    /// </summary>
    private void UpdateRatvarMesmerize(EntityUid ratvarUid, RatvarJusticiarComponent comp, TransformComponent xform)
    {
        _aura.CollectTargets(xform.Coordinates, comp.MesmerizeRange, _lookupBuffer);

        foreach (var target in _lookupBuffer)
        {
            if (target == ratvarUid ||
                TerminatingOrDeleted(target) ||
                EntityManager.IsQueuedForDeletion(target) ||
                _ghostQuery.HasComponent(target) ||
                _cultistQuery.HasComponent(target) ||
                !_humanoidQuery.HasComponent(target))
            {
                continue;
            }

            if (!_mobStateQuery.TryGetComponent(target, out var mobState) || !_mobState.IsAlive(target, mobState))
                continue;

            if (!_examine.InRangeUnOccluded(ratvarUid, target, comp.MesmerizeRange))
                continue;

            _stun.TryAddStunDuration(target, comp.MesmerizeStunDuration);
            _popup.PopupEntity(Loc.GetString("clockwork-ratvar-mesmerize-popup"), target, target, PopupType.LargeCaution);

            if (_actorQuery.TryGetComponent(target, out var actor))
            {
                var msg = Loc.GetString("clockwork-ratvar-mesmerize-popup");
                _chatMan.ChatMessageToOne(
                    ChatChannel.Server,
                    msg,
                    Loc.GetString("chat-manager-server-wrap-message", ("message", msg)),
                    target,
                    false,
                    actor.PlayerSession.Channel,
                    colorOverride: Color.Gold);
            }
        }
    }

    /// <summary>
    /// В ближней ауре перековывает не-культистов в заводных существ (игнорируя MindShield),
    /// а киборгов и ИИ переводит на законы Ратвара.
    /// </summary>
    private void UpdateRatvarConsume(EntityUid ratvarUid, RatvarJusticiarComponent comp, TransformComponent xform)
    {
        _aura.CollectTargets(xform.Coordinates, comp.ConsumeRange, _lookupBuffer);

        _consumeBuffer.Clear();
        _consumeBuffer.AddRange(_lookupBuffer);

        foreach (var target in _consumeBuffer)
        {
            if (target == ratvarUid ||
                TerminatingOrDeleted(target) ||
                EntityManager.IsQueuedForDeletion(target) ||
                _ratvarQuery.HasComponent(target) ||
                _ghostQuery.HasComponent(target) ||
                _godmodeQuery.HasComponent(target) ||
                _cultistQuery.HasComponent(target) ||
                _marauderQuery.HasComponent(target) ||
                _scarabQuery.HasComponent(target) ||
                _clockBorgQuery.HasComponent(target) ||
                _convertedAiCoreQuery.HasComponent(target))
            {
                continue;
            }

            if (!_xformQuery.TryGetComponent(target, out var targetXform))
                continue;

            if (_clockworkAnimalQuery.HasComponent(target))
            {
                if (_mobStateQuery.TryGetComponent(target, out var animalState) && !_mobState.IsDead(target, animalState))
                    _damageable.TryChangeDamage(target, comp.AnimalHealing, true);

                continue;
            }

            var targetCoords = targetXform.Coordinates;

            if (_aiCoreQuery.TryGetComponent(target, out var aiCore))
            {
                if (_borgUpgrade.TryConvertStationAiToClockwork((target, aiCore)))
                {
                    Spawn(comp.ReforgeEffectPrototype, targetCoords);
                    _audio.PlayPvs(comp.ReforgeSound, targetCoords);
                }

                continue;
            }

            if (_borgQuery.TryGetComponent(target, out var borg))
            {
                if (_borgUpgrade.TryConvertBorgFull((target, borg)))
                {
                    Spawn(comp.ReforgeEffectPrototype, targetCoords);
                    _audio.PlayPvs(comp.ReforgeSound, targetCoords);
                    _popup.PopupEntity(Loc.GetString("clockwork-borg-converted"), target, PopupType.Large);
                }

                continue;
            }

            if (!_humanoidQuery.HasComponent(target))
            {
                if (_mobStateQuery.HasComponent(target) &&
                    _worldConversion.TryConvertMobEntity(target, comp.ConversionMap, out _, playEffect: true))
                {
                    _audio.PlayPvs(comp.ReforgeSound, targetCoords);
                }

                continue;
            }

            var isAliveTarget = _mobStateQuery.TryGetComponent(target, out var targetMobState) &&
                                _mobState.IsAlive(target, targetMobState);

            if (isAliveTarget &&
                _mind.TryGetMind(target, out var mindId, out var mindComp) &&
                mindId != default &&
                mindComp.VisitingEntity == null)
            {
                var choice = _random.Next(3);
                EntityUid newBody;
                switch (choice)
                {
                    case 0:
                        newBody = Spawn(comp.MarauderPrototype, targetCoords);
                        _mind.TransferTo(mindId, newBody, mind: mindComp);
                        if (!_roles.MindHasRole<ClockworkCultistRoleComponent>(mindId))
                            AssignRatvarCultistRole(mindId, comp);
                        EnsureComp<ClockworkCultistComponent>(newBody);
                        break;
                    case 1:
                        newBody = Spawn(comp.CogscarabPrototype, targetCoords);
                        _mind.TransferTo(mindId, newBody, mind: mindComp);
                        if (!_roles.MindHasRole<ClockworkCultistRoleComponent>(mindId))
                            AssignRatvarCultistRole(mindId, comp);
                        EnsureComp<ClockworkCultistComponent>(newBody);
                        break;
                    default:
                        newBody = Spawn(comp.CyborgPrototype, targetCoords);
                        _mind.TransferTo(mindId, newBody, mind: mindComp);
                        if (_borgQuery.TryGetComponent(newBody, out var newBorg))
                            _borgUpgrade.TryConvertBorgFull((newBody, newBorg));
                        break;
                }

                _audio.PlayPvs(comp.ReforgeSound, targetCoords);
                _popup.PopupEntity(Loc.GetString("clockwork-ratvar-reforged-popup"), newBody, newBody, PopupType.LargeCaution);
            }

            Spawn(comp.ReforgeEffectPrototype, targetCoords);
            if (_bodyQuery.HasComponent(target))
                _gibbing.Gib(target);
            else
                QueueDel(target);
        }
    }

    private void AssignRatvarCultistRole(EntityUid mind, RatvarJusticiarComponent comp)
    {
        _roles.MindAddRole(mind, comp.MindRoleCultistPrototype);
    }

    private const float MinimumTargetDistance = 0.5f;

    private Vector2 ChooseRatvarDirection(EntityUid ratvarUid, TransformComponent ratvarXform, Vector2 currentDir, RatvarJusticiarComponent comp)
    {
        var ratvarMap = _transform.ToMapCoordinates(ratvarXform.Coordinates);
        var bestDistSq = comp.TargetSearchRange * comp.TargetSearchRange;
        Vector2? targetDir = null;

        var targets = EntityQueryEnumerator<HumanoidProfileComponent, MobStateComponent, TransformComponent>();
        while (targets.MoveNext(out var targetUid, out _, out var mobState, out var targetXform))
        {
            if (targetUid == ratvarUid || _cultistQuery.HasComponent(targetUid) || !_mobState.IsAlive(targetUid, mobState))
                continue;

            if (targetXform.MapID != ratvarMap.MapId)
                continue;

            var delta = _transform.ToMapCoordinates(targetXform.Coordinates).Position - ratvarMap.Position;
            var distSq = delta.LengthSquared();
            if (distSq > MinimumTargetDistance * MinimumTargetDistance && distSq < bestDistSq)
            {
                bestDistSq = distSq;
                targetDir = Vector2.Normalize(delta);
            }
        }

        if (targetDir != null)
            return targetDir.Value;

        if (ratvarXform.GridUid == null)
        {
            var nearestGridDistSq = float.MaxValue;
            Vector2? gridDir = null;
            var grids = EntityQueryEnumerator<MapGridComponent, TransformComponent>();
            while (grids.MoveNext(out _, out _, out var gridXform))
            {
                if (gridXform.MapID != ratvarMap.MapId)
                    continue;

                var delta = _transform.ToMapCoordinates(gridXform.Coordinates).Position - ratvarMap.Position;
                var distSq = delta.LengthSquared();
                if (distSq > MinimumTargetDistance * MinimumTargetDistance && distSq < nearestGridDistSq)
                {
                    nearestGridDistSq = distSq;
                    gridDir = Vector2.Normalize(delta);
                }
            }

            if (gridDir != null)
                return gridDir.Value;
        }

        if (currentDir.LengthSquared() < 0.01f)
            return _random.NextAngle().ToVec();

        var baseAngle = MathF.Atan2(currentDir.Y, currentDir.X);
        var turn = _random.NextFloat(-comp.MaxRandomTurn, comp.MaxRandomTurn);
        var nextAngle = baseAngle + turn;
        return new Vector2(MathF.Cos(nextAngle), MathF.Sin(nextAngle));
    }
}
