using System.Numerics;
using Content.Shared._Sunrise.ClockworkCult.Components;
using Robust.Client.GameObjects;
using Robust.Shared.Timing;

namespace Content.Client._Sunrise.ClockworkCult;

/// <summary>
/// Плавно меняет цвет и прозрачность культиста во время подготовки телепортации плитой,
/// передавая изменение цвета общему визуализатору культовых эффектов.
/// </summary>
public sealed partial class ClockworkTeleportVisualizerSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private ClockworkSpriteColorSystem _colors = default!;
    [Dependency] private SpriteSystem _sprite = default!;
    [Dependency] private EntityQuery<SpriteComponent> _spriteQuery = default!;
    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<ClockworkTeleportChannelingComponent, ComponentStartup>(OnStartup);
        SubscribeLocalEvent<ClockworkTeleportChannelingComponent, ComponentShutdown>(OnShutdown);

        SubscribeLocalEvent<ClockworkReconstructEffectComponent, ComponentStartup>(OnReconstructStartup);
    }

    private void OnReconstructStartup(Entity<ClockworkReconstructEffectComponent> ent, ref ComponentStartup args)
    {
        if (_spriteQuery.TryGetComponent(ent.Owner, out var sprite))
            _sprite.SetScale((ent.Owner, sprite), new Vector2(ent.Comp.MinScale, ent.Comp.MinScale));
    }

    private void OnStartup(Entity<ClockworkTeleportChannelingComponent> ent, ref ComponentStartup args)
    {
        _colors.BeginTeleport(ent.Owner);
    }

    private void OnShutdown(Entity<ClockworkTeleportChannelingComponent> ent, ref ComponentShutdown args)
    {
        _colors.EndTeleport(ent.Owner);
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);

        var curTime = _timing.CurTime;

        // Расширение и сжатие волны используют длительности из компонента.
        var reconstructQuery = EntityQueryEnumerator<ClockworkReconstructEffectComponent, SpriteComponent>();
        while (reconstructQuery.MoveNext(out var uid, out var effect, out var sprite))
        {
            if (effect.SpawnTime == TimeSpan.Zero)
                continue;

            var elapsed = (curTime - effect.SpawnTime).TotalSeconds;
            var expandSec = Math.Max(0.01, effect.ExpandDuration.TotalSeconds);
            var contractSec = Math.Max(0.01, effect.ContractDuration.TotalSeconds);

            float scale;
            if (elapsed <= expandSec)
            {
                var t = Math.Clamp((float)(elapsed / expandSec), 0f, 1f);
                scale = MathHelper.Lerp(effect.MinScale, effect.MaxScale, t);
            }
            else
            {
                var t = Math.Clamp((float)((elapsed - expandSec) / contractSec), 0f, 1f);
                scale = MathHelper.Lerp(effect.MaxScale, effect.MinScale, t);
            }

            _sprite.SetScale((uid, sprite), new Vector2(scale, scale));
        }
    }

}
