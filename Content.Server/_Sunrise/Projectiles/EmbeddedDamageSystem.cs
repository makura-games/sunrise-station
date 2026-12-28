using Content.Shared._Sunrise.Projectiles;
using Content.Shared.Damage;
using Content.Shared.Damage.Systems;
using Content.Shared.Humanoid;
using Content.Shared.Mobs.Systems;
using Content.Shared.Projectiles;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._Sunrise.Projectiles;

public sealed partial class EmbeddedDamageSystem : EntitySystem
{
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private DamageableSystem _damage = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private SharedProjectileSystem _projectile = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<EmbeddedDamageComponent, EmbedEvent>(OnEmbed);
        SubscribeLocalEvent<EmbeddedDamageComponent, EmbedDetachEvent>(OnDetach);
    }

    private void OnEmbed(Entity<EmbeddedDamageComponent> item, ref EmbedEvent args)
    {
        if (HasComp<HumanoidProfileComponent>(args.Embedded))
            EnsureComp<EmbeddedDamageTimerComponent>(item).NextCheck = _timing.CurTime + item.Comp.Interval;
    }

    private void OnDetach(Entity<EmbeddedDamageComponent> item, ref EmbedDetachEvent args)
    {
        RemCompDeferred<EmbeddedDamageTimerComponent>(item);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var now = _timing.CurTime;
        var query = EntityQueryEnumerator<EmbeddedDamageTimerComponent, EmbeddableProjectileComponent, EmbeddedDamageComponent>();
        while (query.MoveNext(out var uid, out var timer, out var projectile, out var settings))
        {
            if (projectile.EmbeddedIntoUid is not { } target || TerminatingOrDeleted(target))
            {
                RemCompDeferred<EmbeddedDamageTimerComponent>(uid);
                continue;
            }

            if (timer.NextCheck > now)
                continue;

            timer.NextCheck = now + settings.Interval;
            if (_mobState.IsDead(target))
                continue;

            if (_random.Prob(settings.PainChance))
                Hurt(target, uid, settings.PainDamage);

            if (TerminatingOrDeleted(uid) || TerminatingOrDeleted(target) ||
                projectile.EmbeddedIntoUid != target || !_random.Prob(settings.FallChance))
                continue;

            _projectile.EmbedDetach(uid, projectile);
            if (!TerminatingOrDeleted(target))
                Hurt(target, uid, settings.FallDamage);
        }
    }

    private void Hurt(EntityUid target, EntityUid item, DamageSpecifier damage)
    {
        _damage.TryChangeDamage(target, damage,
            origin: item, ignoreVariance: true);
    }
}
