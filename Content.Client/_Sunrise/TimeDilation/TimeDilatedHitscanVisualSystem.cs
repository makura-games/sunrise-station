using Content.Shared._Sunrise.TimeDilation;
using Robust.Client.GameObjects;
using Robust.Shared.Utility;

namespace Content.Client._Sunrise.TimeDilation;

/// <summary>Зацикливает видимые кадры исходной анимации луча внутри поля.</summary>
public sealed partial class TimeDilatedHitscanVisualSystem : EntitySystem
{
    private static readonly ResPath BeamRsi = new("Objects/Weapons/Guns/Projectiles/projectiles.rsi");
    private static readonly ResPath StaticLaserRsi = new("Objects/Weapons/Guns/Projectiles/projectiles_tg.rsi");
    private static readonly ResPath TracerRsi = new("_Starlight/Objects/Weapons/Guns/Projectiles/projectiles.rsi");
    private static readonly SpriteSpecifier.Rsi HeavyBeam = new(BeamRsi, "beam_heavy");

    private const float FrameEdgeMargin = 0.00001f;

    [Dependency] private SpriteSystem _sprite = default!;
    [Dependency] private EntityQuery<SpriteComponent> _spriteQuery = default!;

    public override void Initialize()
    {
        SubscribeLocalEvent<TimeDilatedHitscanComponent, AfterAutoHandleStateEvent>(OnState);
    }

    private void OnState(Entity<TimeDilatedHitscanComponent> ent, ref AfterAutoHandleStateEvent args)
    {
        if (!_spriteQuery.TryComp(ent.Owner, out var sprite))
            return;

        var specifier = ent.Comp.Sprite ?? HeavyBeam;
        if (specifier is SpriteSpecifier.Rsi { RsiState: "heavylaser" } staticLaser && staticLaser.RsiPath == StaticLaserRsi)
            specifier = HeavyBeam;

        Entity<SpriteComponent?> spriteEnt = (ent.Owner, sprite);
        _sprite.LayerSetSprite(spriteEnt, 0, specifier);
        _sprite.LayerSetAutoAnimated(spriteEnt, 0, false);
        _sprite.LayerSetColor(spriteEnt, 0, ent.Comp.Color);
        _sprite.LayerSetScale(spriteEnt, 0, ent.Comp.Scale);

        var rsi = _sprite.LayerGetEffectiveRsi(spriteEnt, 0);
        var stateId = _sprite.LayerGetRsiState(spriteEnt, 0);
        if (GetVisibleFrames(specifier) is not { } frames ||
            rsi == null || !rsi.TryGetState(stateId, out var state) || frames.End > state.DelayCount)
        {
            RemComp<TimeDilatedBeamAnimationComponent>(ent.Owner);
            _sprite.LayerSetAnimationTime(spriteEnt, 0, 0f);
            return;
        }

        var animation = EnsureComp<TimeDilatedBeamAnimationComponent>(ent.Owner);
        var time = 0f;
        for (var i = 0; i < frames.First; i++)
            time += state.GetDelay(i);

        animation.Start = time;
        for (var i = frames.First; i < frames.End; i++)
            time += state.GetDelay(i);

        animation.End = time;
        ApplyFrame(spriteEnt, animation);
    }

    public override void FrameUpdate(float frameTime)
    {
        var query = EntityQueryEnumerator<TimeDilatedBeamAnimationComponent, TimeDilatedHitscanComponent, SpriteComponent>();
        while (query.MoveNext(out var uid, out var animation, out var pulse, out var sprite))
        {
            if (pulse.TimeScale == 0f)
                continue;

            // При сильном замедлении кадры успевают смениться за время пролёта.
            var playbackRate = 0.4f + 0.6f * pulse.TimeScale;
            var loopDuration = Math.Clamp(animation.End - animation.Start, 0.2f, 0.5f);
            animation.Phase = (animation.Phase + frameTime * playbackRate / loopDuration) % 1f;
            ApplyFrame((uid, sprite), animation);
        }
    }

    private void ApplyFrame(Entity<SpriteComponent?> sprite, TimeDilatedBeamAnimationComponent animation)
    {
        var first = animation.Start + FrameEdgeMargin;
        var last = Math.Max(first, animation.End - FrameEdgeMargin);
        _sprite.LayerSetAnimationTime(sprite, 0, first + (last - first) * animation.Phase);
    }

    private static (int First, int End)? GetVisibleFrames(SpriteSpecifier specifier)
    {
        if (specifier is not SpriteSpecifier.Rsi rsi)
            return null;

        // Правая граница исключает кадры, на которых луч уже гаснет.
        if (rsi.RsiPath == BeamRsi)
        {
            return rsi.RsiState switch
            {
                "beam" or "beam_xenoborg" or "beam_xeno_fire" => (1, 5),
                "beam_blue" or "beam_omni" or "beam_heavy" or "beam_heavy2" or
                    "beam_xenoborg_heavy" or "u_laser" or "xray" or "laser_pointer" => (0, 5),
                _ => null,
            };
        }

        return rsi.RsiPath == TracerRsi && rsi.RsiState == "trace" ? (1, 5) : null;
    }
}
