using Content.Shared.EntityEffects;
using Content.Shared.EntityEffects.Effects.StatusEffects;
using Content.Shared.StatusEffectNew;
using Content.Shared.Stunnable;

namespace Content.Shared._Sunrise.EntityEffects.Effects.Transform;

/// <summary>Меняет оглушение штатным API, включая события оглушения и выпадение предметов из рук.</summary>
public sealed partial class SunriseModifyStun : BaseStatusEntityEffect<SunriseModifyStun>;

public sealed partial class SunriseModifyStunEntityEffectSystem : EntityEffectSystem<MetaDataComponent, SunriseModifyStun>
{
    [Dependency] private SharedStunSystem _stun = default!;
    [Dependency] private StatusEffectsSystem _status = default!;

    protected override void Effect(Entity<MetaDataComponent> entity, ref EntityEffectEvent<SunriseModifyStun> args)
    {
        var duration = args.Effect.Time * args.Scale;
        switch (args.Effect.Type)
        {
            case StatusEffectMetabolismType.Add when duration is { } time:
                _stun.TryAddStunDuration(entity, time);
                break;
            case StatusEffectMetabolismType.Update:
                _stun.TryUpdateStunDuration(entity, duration);
                break;
            case StatusEffectMetabolismType.Remove:
                _status.TryRemoveTime(entity, SharedStunSystem.StunId, duration);
                break;
            case StatusEffectMetabolismType.Set:
                if (duration <= TimeSpan.Zero)
                {
                    _status.TryRemoveStatusEffect(entity, SharedStunSystem.StunId);
                    break;
                }
                if (_status.TrySetStatusEffectDuration(entity, SharedStunSystem.StunId, duration))
                    _stun.TryUpdateStunDuration(entity, duration);
                break;
        }
    }
}
