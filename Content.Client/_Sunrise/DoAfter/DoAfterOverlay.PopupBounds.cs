using System.Numerics;
using Robust.Client.Graphics;

namespace Content.Client.DoAfter;

public sealed partial class DoAfterOverlay
{
    private readonly List<PopupObstacle> _popupBounds = new();
    private IClydeViewport? _popupViewport;
    private uint _popupFrame;

    // Проход WorldSpaceBelowFOV предшествует ScreenSpace у той же камеры.
    private void BeginPopupBounds(IClydeViewport viewport)
    {
        _popupViewport = viewport;
        _popupFrame = _timing.CurFrame;
        _popupBounds.Clear();
    }

    private void RecordPopupBounds(EntityUid source, Matrix3x2 transform, Vector2 position, Texture texture)
    {
        var local = Box2.FromDimensions(position, texture.Size / (float)EyeManager.PixelsPerMeter);
        _popupBounds.Add(new PopupObstacle(source, transform, local));
    }

    internal IReadOnlyList<PopupObstacle> GetPopupBounds(IClydeViewport viewport)
    {
        return _popupViewport == viewport && _popupFrame == _timing.CurFrame
            ? _popupBounds
            : Array.Empty<PopupObstacle>();
    }

    internal readonly record struct PopupObstacle(EntityUid Source, Matrix3x2 Transform, Box2 Local)
    {
        public UIBox2 Project(Matrix3x2 worldToScreen)
        {
            var matrix = Transform * worldToScreen;
            var a = Vector2.Transform(Local.BottomLeft, matrix);
            var b = Vector2.Transform(Local.BottomRight, matrix);
            var c = Vector2.Transform(Local.TopLeft, matrix);
            var d = Vector2.Transform(Local.TopRight, matrix);
            var min = Vector2.Min(Vector2.Min(a, b), Vector2.Min(c, d));
            var max = Vector2.Max(Vector2.Max(a, b), Vector2.Max(c, d));
            return new UIBox2(MathF.Floor(min.X), MathF.Floor(min.Y), MathF.Ceiling(max.X), MathF.Ceiling(max.Y));
        }
    }
}
