using System.Linq;
using System.Numerics;
using Content.Shared.Movement.Components;
using Content.Shared.Movement.Systems;
using Content.Shared.StatusEffect;
using Content.Shared.StatusEffectNew.Components;

namespace Content.Server._Sunrise.Anomaly;

public sealed partial class TemporalAnomalySystem
{
    [Dependency] private MovementModStatusSystem _recallMovementStatuses = default!;

#pragma warning disable CS0618 // Снимок поддерживает ещё не перенесённые эффекты старой системы.
    [Dependency] private StatusEffectsSystem _recallLegacyStatuses = default!;

    private void CaptureRecallStatuses(EntityUid target, TemporalAnomalySnapshot snapshot)
    {
        if (TryComp<StatusEffectContainerComponent>(target, out var container) &&
            container.ActiveStatusEffects is { } effects)
        {
            foreach (var effect in effects.ContainedEntities)
            {
                if (!TryComp<StatusEffectComponent>(effect, out var status) ||
                    status.EndEffectTime is not { } end || end <= _timing.CurTime ||
                    MetaData(effect).EntityPrototype is not { } prototype)
                    continue;

                var start = status.StartEffectTime > _timing.CurTime ? status.StartEffectTime : _timing.CurTime;
                Vector2? movement = TryComp<MovementModStatusEffectComponent>(effect, out var speed)
                    ? new Vector2(speed.WalkSpeedModifier, speed.SprintSpeedModifier)
                    : null;
                Vector2? friction = TryComp<FrictionStatusEffectComponent>(effect, out var drag)
                    ? new Vector2(drag.FrictionModifier, drag.AccelerationModifier)
                    : null;
                (snapshot.Statuses ??= new())[prototype.ID] =
                    new TemporalStatusSnapshot(end - start, start - _timing.CurTime, movement, friction);
            }
        }

        if (!TryComp<StatusEffectsComponent>(target, out var legacy))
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
        if (TryComp<StatusEffectContainerComponent>(target, out var container) &&
            container.ActiveStatusEffects is { } effects)
        {
            // Список копируется: удаление эффекта меняет его контейнер.
            foreach (var effect in effects.ContainedEntities.ToArray())
            {
                if (TryComp<StatusEffectComponent>(effect, out var status) && status.EndEffectTime != null)
                    Del(effect);
            }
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

        if (!TryComp<StatusEffectsComponent>(target, out var legacy))
            return;
        foreach (var (id, status) in legacy.ActiveEffects.ToArray())
        {
            if (status.Cooldown.Item2 != TimeSpan.MaxValue)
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
