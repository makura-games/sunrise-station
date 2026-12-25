using System.Numerics;
using Content.Client.Popups;
using Content.Shared.Popups;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._Sunrise.Popups;

/// <summary>
/// Раскладывает существующие сообщения PopupSystem в пределах одного окна или прохода камеры.
/// Сроки жизни, повторы и предсказание остаются в PopupSystem.
/// </summary>
internal sealed class SunrisePopupPresenter : SunrisePopupRenderer
{
    private readonly SunriseFloatingPopupOverlay _overlay;
    private readonly PopupSystem _popups;
    internal override SunrisePopupSettings Settings => _overlay.Settings;
    internal float Duration => Settings.Duration;
    private readonly List<WorldLabel> _visible = new();
    private readonly record struct WorldLabel(PopupSystem.WorldPopupLabel Label, Vector2 Anchor,
        float Below, int Priority, int Order, bool Action);
    public bool HasWorldText =>
        Settings.EnhancedText && _popups.WorldLabels.Count != 0 ||
        Settings.EnhancedEmotes && _overlay.Actions.Count != 0;

    public SunrisePopupPresenter(SunriseFloatingPopupOverlay overlay, PopupSystem popups,
        IResourceCache resources) : base(resources)
    {
        _overlay = overlay;
        _popups = popups;
    }

    public void Clear()
    {
        _visible.Clear();
        Placement.Clear();
        Placement.AvoidOverlap = Settings.AvoidOverlap;
    }

    public void DrawWorld(in OverlayDrawArgs args, Matrix3x2 matrix, float scale)
    {
        if (!HasWorldText)
            return;

        var viewer = _overlay.GetTextViewer(args);
        var viewerX = Vector2.Transform(viewer.Position, matrix).X;
        if (Settings.EnhancedText)
        {
            foreach (var label in _popups.WorldLabels)
            {
                if (!label.LegacyDamage)
                    Collect(label, false, args, viewer, matrix);
            }
        }

        if (Settings.EnhancedEmotes)
        {
            foreach (var action in _overlay.Actions)
                Collect(action, true, args, viewer, matrix);
        }

        _visible.Sort(static (a, b) =>
        {
            var priority = a.Priority.CompareTo(b.Priority);
            if (priority != 0)
                return priority;
            var age = a.Label.TotalTime.CompareTo(b.Label.TotalTime);
            return age != 0 ? age : b.Order.CompareTo(a.Order);
        });
        foreach (var item in _visible)
        {
            var label = item.Label;
            var offset = 0f;
            if (Settings.Animations && label.Type is PopupType.SmallFloating or PopupType.MediumCautionFloating)
                offset = (item.Anchor.X >= viewerX ? 1 : -1) * MathF.Min(8, 12 * label.TotalTime);

            DrawLabel(args.ScreenHandle, label, item.Anchor, args.ViewportBounds, scale, offset, item.Below, item.Action);
        }
    }

    private void Collect(PopupSystem.WorldPopupLabel label, bool action, in OverlayDrawArgs args,
        Robust.Shared.Map.MapCoordinates viewer, Matrix3x2 matrix)
    {
        if (!_overlay.TryGetTextAnchor(label, args, viewer, matrix, out var anchor, out var below, out var tier))
            return;

        var priority = tier * 3 + (action ? 2 : IsCaution(label.Type) ? 0 : 1);
        _visible.Add(new WorldLabel(label, anchor, below, priority, _visible.Count, action));
    }

    public void DrawCursor(DrawingHandleScreen handle, float scale, WindowRoot root)
    {
        if (_popups.CursorLabels.Count == 0)
            return;

        Clear();
        var screen = new UIBox2(0, 0, root.PixelWidth, root.PixelHeight);
        scale *= Settings.TextScale;
        foreach (var label in _popups.CursorLabels)
        {
            if (label.InitialPos.Window == root.Window.Id)
                DrawLabel(handle, label, label.InitialPos.Position, screen, scale);
        }
        Clear();
    }
}
