using Content.Shared.EntityEffects;
using Content.Shared.Throwing;
using Robust.Shared.Network;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Events;
using Robust.Shared.Timing;

namespace Content.Shared._Sunrise.Throwing;

/// <summary>Применяет эффекты столкновения один раз и очищает их при завершении броска или истечении времени.</summary>
public sealed partial class ThrownImpactEffectsSystem : EntitySystem
{
    [Dependency] private SharedEntityEffectsSystem _effects = default!;
    [Dependency] private ThrownItemSystem _thrown = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private INetManager _net = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<ThrownImpactEffectsComponent, StartCollideEvent>(OnCollide);
        SubscribeLocalEvent<ThrownImpactEffectsComponent, StopThrowEvent>(OnStopThrow);
        SubscribeLocalEvent<ThrownImpactEffectsComponent, LandEvent>(OnLand);
    }

    private void OnCollide(Entity<ThrownImpactEffectsComponent> ent, ref StartCollideEvent args)
    {
        if (_net.IsClient || ent.Comp.LifeStage >= ComponentLifeStage.Stopping ||
            args.OtherEntity == ent.Comp.Origin || !args.OtherFixture.Hard ||
            !TryComp<PhysicsComponent>(args.OtherEntity, out var physics) || physics.BodyType != BodyType.Static)
            return;

        var effects = ent.Comp.Effects;
        var origin = ent.Comp.Origin;
        RemComp<ThrownImpactEffectsComponent>(ent.Owner);
        _effects.TryApplyEffects(ent.Owner, effects, user: origin);
        if (TryComp<ThrownItemComponent>(ent, out var thrown))
            _thrown.StopThrow(ent.Owner, thrown);
    }

    private void OnStopThrow(Entity<ThrownImpactEffectsComponent> ent, ref StopThrowEvent args)
    {
        RemComp<ThrownImpactEffectsComponent>(ent.Owner);
    }

    private void OnLand(Entity<ThrownImpactEffectsComponent> ent, ref LandEvent args)
    {
        RemComp<ThrownImpactEffectsComponent>(ent.Owner);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (_net.IsClient)
            return;

        var query = EntityQueryEnumerator<ThrownImpactEffectsComponent>();
        while (query.MoveNext(out var uid, out var comp))
        {
            if (!Paused(uid) && _timing.CurTime >= comp.ExpireTime)
                RemComp<ThrownImpactEffectsComponent>(uid);
        }
    }
}
