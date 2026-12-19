using Content.Shared._Sunrise.StatusEffects;
using Content.Shared._Sunrise.TimeDilation;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.Mobs.Systems;
using Content.Shared.StatusEffectNew;
using Content.Shared.StatusEffectNew.Components;
using Robust.Shared.Timing;

namespace Content.Server._Sunrise.StatusEffects;

/// <summary>
/// Истощает выносливость, прекращая эффект при смерти, окончании срока или первом стамина-крите.
/// </summary>
public sealed partial class StaminaDrainStatusEffectSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedStaminaSystem _stamina = default!;
    [Dependency] private SharedTimeDilationSystem _timeDilation = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private EntityQuery<StaminaComponent> _staminaQuery = default!;

    public override void Initialize()
    {
        base.Initialize();
        UpdatesAfter.Add(typeof(StatusEffectsSystem));
        UpdatesAfter.Add(typeof(SharedTimeDilationSystem));
        SubscribeLocalEvent<StaminaDrainStatusEffectComponent, StatusEffectAppliedEvent>(OnApplied);
    }

    private void OnApplied(Entity<StaminaDrainStatusEffectComponent> ent, ref StatusEffectAppliedEvent args)
    {
        ent.Comp.NextTick = _timing.CurTime + ent.Comp.Interval;
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<StaminaDrainStatusEffectComponent, StatusEffectComponent>();
        while (query.MoveNext(out var uid, out var drain, out var effect))
        {
            if (!effect.Applied || effect.AppliedTo is not { } target || EntityManager.IsQueuedForDeletion(uid))
                continue;

            if (effect.EndEffectTime <= now || drain.Interval <= TimeSpan.Zero || drain.Damage <= 0f ||
                !_staminaQuery.TryComp(target, out var stamina) || stamina.Critical || _mobState.IsDead(target))
            {
                QueueDel(uid);
                continue;
            }

            // Интервал и срок эффекта должны идти по одному личному времени цели.
            var speed = _timeDilation.GetTimerSpeed(target);
            drain.NextTick += _timing.TickPeriod * (1f - speed);
            if (speed == 0f || now < drain.NextTick)
                continue;

            drain.NextTick = now + drain.Interval;
            _stamina.TakeStaminaDamage(target, drain.Damage, stamina,
                source: Exists(drain.Source) ? drain.Source : null,
                with: Exists(drain.Weapon) ? drain.Weapon : null);

            // Повторные импульсы не должны продлевать крит или заново оглушать уже оправившуюся цель.
            if (stamina.Critical)
                QueueDel(uid);
        }
    }
}
