using System.Numerics;
using Content.Shared.DoAfter;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Shared.Utility;

namespace Content.Client._Sunrise.Shaders.PostProcess;

// DoAfter-полоска своего персонажа рисуется без освещения и иначе светилась бы, как лампа.
public sealed partial class ScreenPostProcessOverlay
{
    private static readonly SpriteSpecifier.Rsi DoAfterBarSprite =
        new(new ResPath("/Textures/Interface/Misc/progress_bar.rsi"), "icon");

    private Vector2 _doAfterBarSize;
    private readonly List<Box2Rotated> _doAfterBars = new();

    private void InitializeDoAfter()
    {
        _doAfterBarSize = (Vector2) _sprite.Frame0(DoAfterBarSprite).Size / EyeManager.PixelsPerMeter;
    }

    // Столбец над спрайтом, по которому полоски выезжают и складываются стопкой, как в DoAfterOverlay.
    private void CollectDoAfterBars(in OverlayDrawArgs args)
    {
        _doAfterBars.Clear();
        var rotation = args.Viewport.Eye?.Rotation ?? Angle.Zero;
        var bounds = args.WorldAABB.Enlarged(5f);

        var query = _entMan.AllEntityQueryEnumerator<ActiveDoAfterComponent, DoAfterComponent, SpriteComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out _, out var doAfter, out var sprite, out var xform))
        {
            if (xform.MapID != args.MapId || doAfter.DoAfters.Count == 0)
                continue;

            var position = _xform.GetWorldPosition(xform);
            if (!bounds.Contains(position))
                continue;

            var finished = _sprite.GetLocalBounds((uid, sprite)).Height / 2f + 0.05f;
            var top = finished + _doAfterBarSize.Y * doAfter.DoAfters.Count;
            var box = new Box2(-_doAfterBarSize.X / 2f, finished / 6f, _doAfterBarSize.X / 2f, top).Translated(position);
            _doAfterBars.Add(new Box2Rotated(box, -rotation, position));
        }
    }

    private void CutDoAfterBars(DrawingHandleWorld handle)
    {
        if (_doAfterBars.Count == 0)
            return;

        handle.UseShader(_wetCoverShader);
        foreach (var box in _doAfterBars)
        {
            handle.DrawRect(box, Color.White);
        }
    }
}
