using System.Linq;
using System.Numerics;
using Content.Shared._Sunrise.Shipyard.Events;
using Content.Shared.DoAfter;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Shared.Containers;
using Robust.Shared.Enums;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Client._Sunrise.Shipyard;

/// <summary>
/// Механическая полоса разговора с диспетчером и анимированный смайлик телефона над игроком.
/// </summary>
public sealed class ShipyardEmergencyCallOverlay : Overlay
{
    private static readonly ResPath ProgressRsi = new("/Textures/_Sunrise/Interface/Machines/mechanical_progress_bar.rsi");
    private readonly IEntityManager _entities;
    private readonly IGameTiming _timing;
    private readonly SpriteSystem _sprite;
    private readonly SharedTransformSystem _transform;
    private readonly SharedContainerSystem _containers;
    private readonly Texture _base;
    private readonly Texture[] _progress;
    private readonly SpriteSpecifier.Rsi _telephone = new(new ResPath("/Textures/_Sunrise/Interface/Misc/smiles.rsi"), "telephone");
    private readonly SpriteSpecifier.Rsi _interrupted = new(ProgressRsi, "production_interrupted");

    public override OverlaySpace Space => OverlaySpace.WorldSpaceBelowFOV;

    public ShipyardEmergencyCallOverlay(IEntityManager entities, IGameTiming timing)
    {
        _entities = entities;
        _timing = timing;
        _sprite = entities.System<SpriteSystem>();
        _transform = entities.System<SharedTransformSystem>();
        _containers = entities.System<SharedContainerSystem>();
        _base = _sprite.Frame0(new SpriteSpecifier.Rsi(ProgressRsi, "base"));
        _progress = Enumerable.Range(0, 11)
            .Select(step => _sprite.Frame0(new SpriteSpecifier.Rsi(ProgressRsi, $"progress_{step * 10}")))
            .ToArray();
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        var handle = args.WorldHandle;
        var rotation = Matrix3Helpers.CreateRotation(-(args.Viewport.Eye?.Rotation ?? Angle.Zero));
        var now = _timing.CurTime;
        var query = _entities.AllEntityQueryEnumerator<ActiveDoAfterComponent, DoAfterComponent, SpriteComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out _, out var doAfters, out var sprite, out var xform))
        {
            if (xform.MapID != args.MapId || !sprite.Visible || _containers.IsEntityOrParentInContainer(uid))
                continue;

            var worldPosition = _transform.GetWorldPosition(xform);
            if (!args.WorldAABB.Enlarged(5f).Contains(worldPosition))
                continue;

            foreach (var doAfter in doAfters.DoAfters.Values)
            {
                if (doAfter.Args.Event is not ShipyardEmergencyCallDoAfterEvent)
                    continue;

                var elapsed = (doAfter.CancelledTime ?? now) - doAfter.StartTime;
                var finished = doAfter.CancelledTime ?? doAfter.StartTime + doAfter.Args.Delay;
                var alpha = 1f - (float) Math.Clamp((now - finished).TotalSeconds / 0.2, 0, 1);
                if (alpha <= 0)
                    continue;

                var ratio = doAfter.Args.Delay <= TimeSpan.Zero ? 1 : Math.Clamp(elapsed / doAfter.Args.Delay, 0, 1);
                var bounds = _sprite.GetLocalBounds((uid, sprite));
                var height = sprite.Offset.Y + bounds.Height / 2f + 0.05f;
                // У кадров полосы 49 прозрачных пикселей под видимой частью.
                var barPosition = new Vector2(-_base.Width / 2f, -49f) / EyeManager.PixelsPerMeter + new Vector2(0, height);
                handle.SetTransform(Matrix3x2.Multiply(rotation, Matrix3Helpers.CreateTranslation(worldPosition)));
                var color = Color.White.WithAlpha(alpha);
                if (doAfter.Cancelled)
                    handle.DrawTexture(_sprite.GetFrame(_interrupted, now), barPosition, color);
                else
                {
                    handle.DrawTexture(_base, barPosition, color);
                    handle.DrawTexture(_progress[(int) Math.Floor(ratio * 10)], barPosition, color);
                    var telephone = _sprite.GetFrame(_telephone, now - doAfter.StartTime);
                    handle.DrawTexture(telephone,
                        new Vector2(-telephone.Width / 2f / EyeManager.PixelsPerMeter, height + 0.55f), color);
                }
            }
        }
        handle.SetTransform(Matrix3x2.Identity);
    }
}
