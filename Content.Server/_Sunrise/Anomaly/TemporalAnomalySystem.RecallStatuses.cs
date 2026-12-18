using System.Numerics;
using Content.Shared.Movement.Components;
using Content.Shared.Movement.Systems;
using Content.Shared.StatusEffect;
using Content.Shared.StatusEffectNew.Components;

namespace Content.Server._Sunrise.Anomaly;

public sealed partial class TemporalAnomalySystem
{
    [Dependency] private MovementModStatusSystem _recallMovementStatuses = default!;
    [Dependency] private EntityQuery<StatusEffectContainerComponent> _recallStatusContainerQuery = default!;
    [Dependency] private EntityQuery<StatusEffectComponent> _recallStatusEffectQuery = default!;
    [Dependency] private EntityQuery<MovementModStatusEffectComponent> _recallMovementStatusQuery = default!;
    [Dependency] private EntityQuery<FrictionStatusEffectComponent> _recallFrictionStatusQuery = default!;

#pragma warning disable CS0618 // Снимок поддерживает ещё не перенесённые эффекты старой системы.
    [Dependency] private StatusEffectsSystem _recallLegacyStatuses = default!;
    [Dependency] private EntityQuery<StatusEffectsComponent> _recallLegacyStatusQuery = default!;

    private readonly List<EntityUid> _statusEffectsToRemove = new();
    private readonly List<string> _legacyStatusesToRemove = new();

    private void CaptureRecallStatuses(EntityUid target, TemporalAnomalySnapshot snapshot)
    {
        if (_recallStatusContainerQuery.TryComp(target, out var container) &&
            container.ActiveStatusEffects is { } effects)
        {
            foreach (var effect in effects.ContainedEntities)
            {
                if (!_recallStatusEffectQuery.TryComp(effect, out var status) ||
                    status.EndEffectTime is not { } end || end <= _timing.CurTime ||
                    _recallMetaQuery.Comp(effect).EntityPrototype is not { } prototype)
                    continue;

                var start = status.StartEffectTime > _timing.CurTime ? status.StartEffectTime : _timing.CurTime;
                Vector2? movement = _recallMovementStatusQuery.TryComp(effect, out var speed)
                    ? new Vector2(speed.WalkSpeedModifier, speed.SprintSpeedModifier)
                    : null;
                Vector2? friction = _recallFrictionStatusQuery.TryComp(effect, out var drag)
                    ? new Vector2(drag.FrictionModifier, drag.AccelerationModifier)
                    : null;
                (snapshot.Statuses ??= new())[prototype.ID] =
                    new TemporalStatusSnapshot(end - start, start - _timing.CurTime, movement, friction);
            }
        }

        if (!_recallLegacyStatusQuery.TryComp(target, out var legacy))
            return;
        foreach (var (id, status) in legacy.ActiveEffects)
        {
            var remaining = status.Cooldown.Item2 - _timing.CurTime;
            if (remaining > TimeSpan.Zero && status.Cooldown.Item2 != TimeSpan.MaxValue)
                (snapshot.LegacyStatuses ??= new())[id] =
                    new TemporalLegacyStatusSnapshot(remaining, status.CooldownRefresh, status.RelevantComponent);
        }
    }

    private void RestoreRecallStatuses(EntityUid target, TemporalAnomalySnapshot snapshot)
    {
        if (_recallStatusContainerQuery.TryComp(target, out var container) &&
            container.ActiveStatusEffects is { } effects &&
            effects.ContainedEntities.Count > 0)
        {
            // Список копируется без аллокации массива: удаление эффекта меняет его контейнер.
            _statusEffectsToRemove.Clear();
            foreach (var effect in effects.ContainedEntities)
            {
                if (_recallStatusEffectQuery.TryComp(effect, out var status) && status.EndEffectTime != null)
                    _statusEffectsToRemove.Add(effect);
            }

            foreach (var effect in _statusEffectsToRemove)
                Del(effect);
        }

        if (snapshot.Statuses != null)
            foreach (var (prototype, status) in snapshot.Statuses)
            {
                if (!_recallStatuses.TrySetStatusEffectDuration(target,
                        prototype,
                        out var restored,
                        status.Duration,
                        status.Delay))
                    continue;
                if (status.Movement is { } movement)
                    _recallMovementStatuses.TryUpdateMovementStatus(target, restored.Value, movement.X, movement.Y);
                if (status.Friction is { } friction)
                {
                    _recallMovementStatuses.TryUpdateFrictionModDuration(target,
                        status.Duration,
                        friction.X,
                        friction.Y);
                    // API модификаторов обновляет длительность; восстанавливаем также исходную задержку применения.
                    _recallStatuses.TrySetStatusEffectDuration(target, prototype, status.Duration, status.Delay);
                }
            }

        if (!_recallLegacyStatusQuery.TryComp(target, out var legacy))
            return;

        if (legacy.ActiveEffects.Count > 0)
        {
            _legacyStatusesToRemove.Clear();
            foreach (var (id, status) in legacy.ActiveEffects)
            {
                if (status.Cooldown.Item2 != TimeSpan.MaxValue)
                    _legacyStatusesToRemove.Add(id);
            }

            foreach (var id in _legacyStatusesToRemove)
                _recallLegacyStatuses.TryRemoveStatusEffect(target, id, legacy);
        }

        if (snapshot.LegacyStatuses != null)
            foreach (var (id, status) in snapshot.LegacyStatuses)
            {
                if (status.Component is { } component)
                    _recallLegacyStatuses.TryAddStatusEffect(target,
                        id,
                        status.Duration,
                        status.Refresh,
                        component,
                        legacy);
                else
                    _recallLegacyStatuses.TryAddStatusEffect(target, id, status.Duration, status.Refresh, legacy);
            }
    }
#pragma warning restore CS0618
}
