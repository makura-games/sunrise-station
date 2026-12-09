using System.Numerics;
using Content.Shared._Sunrise.Popups;
using Robust.Client.Graphics;

namespace Content.Client._Sunrise.Popups;

public sealed partial class SunriseFloatingPopupOverlay
{
    // Координаты парных отрезков заданы в сетке 12×12 и создаются один раз, а не в цикле отрисовки.
    private static readonly Dictionary<SunriseFloatingPopupGlyph, Vector2[]> GlyphLines = new()
    {
        [SunriseFloatingPopupGlyph.Impact] =
        [
            new(2, 10), new(1, 5), new(1, 5), new(4, 5), new(4, 5), new(4, 2), new(4, 2), new(9, 2), new(9, 2),
            new(11, 6), new(11, 6), new(9, 10), new(9, 10), new(2, 10)
        ],
        [SunriseFloatingPopupGlyph.Slash] = [new(2, 11), new(7, 1), new(6, 11), new(11, 1)],
        [SunriseFloatingPopupGlyph.Pierce] = [new(2, 10), new(10, 2), new(5, 2), new(10, 2), new(10, 2), new(10, 7)],
        [SunriseFloatingPopupGlyph.Flame] =
        [
            new(6, 1), new(3, 5), new(3, 5), new(1, 8), new(1, 8), new(4, 11), new(4, 11), new(9, 11), new(9, 11),
            new(11, 7), new(11, 7), new(8, 4), new(8, 4), new(7, 7), new(7, 7), new(6, 1)
        ],
        [SunriseFloatingPopupGlyph.Snowflake] =
        [
            new(6, 0), new(6, 12), new(1, 3), new(11, 9), new(1, 9), new(11, 3), new(3, 1), new(6, 3), new(6, 3),
            new(9, 1), new(3, 11), new(6, 9), new(6, 9), new(9, 11)
        ],
        [SunriseFloatingPopupGlyph.Lightning] =
        [
            new(7, 0), new(2, 7), new(2, 7), new(6, 7), new(6, 7), new(4, 12), new(4, 12), new(11, 4), new(11, 4),
            new(7, 4), new(7, 4), new(7, 0)
        ],
        [SunriseFloatingPopupGlyph.Poison] =
        [
            new(6, 1), new(2, 7), new(2, 7), new(3, 11), new(3, 11), new(9, 11), new(9, 11), new(10, 7), new(10, 7),
            new(6, 1), new(4, 6), new(8, 10), new(4, 10), new(8, 6)
        ],
        [SunriseFloatingPopupGlyph.Radiation] =
        [
            new(6, 6), new(3, 1), new(3, 1), new(9, 1), new(9, 1), new(6, 6), new(6, 6), new(0, 7), new(0, 7),
            new(3, 12), new(3, 12), new(6, 6), new(6, 6), new(9, 12), new(9, 12), new(12, 7), new(12, 7), new(6, 6)
        ],
        [SunriseFloatingPopupGlyph.Breathing] =
        [
            new(6, 1), new(6, 6), new(6, 6), new(3, 3), new(3, 3), new(1, 6), new(1, 6), new(1, 11), new(1, 11),
            new(5, 10), new(5, 10), new(5, 6), new(6, 6), new(9, 3), new(9, 3), new(11, 6), new(11, 6), new(11, 11),
            new(11, 11), new(7, 10), new(7, 10), new(7, 6)
        ],
        [SunriseFloatingPopupGlyph.Blood] =
        [
            new(6, 1), new(1, 8), new(1, 8), new(3, 11), new(3, 11), new(9, 11), new(9, 11), new(11, 8), new(11, 8),
            new(6, 1)
        ],
        [SunriseFloatingPopupGlyph.Cell] =
        [
            new(3, 1), new(9, 1), new(9, 1), new(12, 6), new(12, 6), new(9, 11), new(9, 11), new(3, 11), new(3, 11),
            new(0, 6), new(0, 6), new(3, 1)
        ],
        [SunriseFloatingPopupGlyph.Acid] =
        [
            new(7, 0), new(3, 6), new(3, 6), new(5, 8), new(5, 8), new(9, 8), new(9, 8), new(10, 6), new(10, 6),
            new(7, 0), new(0, 11), new(12, 11), new(1, 9), new(3, 11), new(10, 11), new(12, 9)
        ],
        [SunriseFloatingPopupGlyph.Crack] =
        [
            new(1, 1), new(11, 1), new(11, 1), new(11, 11), new(11, 11), new(1, 11), new(1, 11), new(1, 1), new(7, 1),
            new(4, 5), new(4, 5), new(8, 7), new(8, 7), new(5, 11)
        ],
        [SunriseFloatingPopupGlyph.Star] =
            [new(6, 0), new(6, 12), new(0, 6), new(12, 6), new(2, 2), new(10, 10), new(2, 10), new(10, 2)],
        [SunriseFloatingPopupGlyph.Wound] = [new(1, 11), new(11, 1), new(1, 5), new(7, 11), new(4, 2), new(10, 8)],
        [SunriseFloatingPopupGlyph.Cross] = [new(6, 1), new(6, 11), new(1, 6), new(11, 6)],
    };

    private static readonly Vector2[] GearOutline = CreateGearOutline();

    private void DrawGlyph(DrawingHandleScreen handle,
        SunriseFloatingPopupGlyph glyph,
        Vector2 position,
        float scale,
        Color color)
    {
        if (glyph == SunriseFloatingPopupGlyph.Gear)
        {
            for (var i = 1; i < GearOutline.Length; i++)
                DrawGlyphLine(handle,
                    position + GearOutline[i - 1] * scale,
                    position + GearOutline[i] * scale,
                    scale,
                    color);
            handle.DrawCircle(position + new Vector2(6 * scale), 1.8f * scale, color, false);
            return;
        }

        if (!GlyphLines.TryGetValue(glyph, out var lines))
            return;
        for (var i = 0; i < lines.Length; i += 2)
            DrawGlyphLine(handle, position + lines[i] * scale, position + lines[i + 1] * scale, scale, color);
        if (glyph == SunriseFloatingPopupGlyph.Cell)
            handle.DrawCircle(position + new Vector2(6 * scale), 1.7f * scale, color);
    }

    private void DrawGlyphLine(DrawingHandleScreen handle, Vector2 from, Vector2 to, float scale, Color color)
    {
        var direction = to - from;
        if (direction.LengthSquared() <= float.Epsilon)
            return;
        var side = Vector2.Normalize(new Vector2(-direction.Y, direction.X)) * (0.65f * scale);
        _lineVertices[0] = from - side;
        _lineVertices[1] = from + side;
        _lineVertices[2] = to - side;
        _lineVertices[3] = to + side;
        handle.DrawPrimitives(DrawPrimitiveTopology.TriangleStrip, _lineVertices, color);
    }

    private static Vector2[] CreateGearOutline()
    {
        var outline = new Vector2[25];
        for (var i = 0; i < outline.Length; i++)
        {
            var angle = i * MathF.Tau / 24;
            var radius = i % 3 == 0 ? 4 : 5.5f;
            outline[i] = new Vector2(6) + new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * radius;
        }

        return outline;
    }
}
