using System.Numerics;
using Robust.Client.Graphics;
using Robust.Shared.Map;

namespace Content.Client._Sunrise.Popups;

public sealed partial class SunriseFloatingPopupOverlay
{
    private readonly record struct NumberAnchor(Vector2 Top, float Bottom, int Priority);
    private readonly record struct NumberGroup(SunriseFloatingPopupSystem.PopupGroup Group,
        NumberAnchor Anchor, int Order);
    private readonly Dictionary<EntityUid, NumberAnchor?> _anchors = new();
    private readonly List<NumberGroup> _numbers = new();

    internal void DrawNumbers(SunriseFloatingPopupSystem system, SunriseDamageRenderer renderer,
        in OverlayDrawArgs args, Matrix3x2 matrix, float numberScale)
    {
        _anchors.Clear();
        _numbers.Clear();
        var viewer = args.Viewport.Eye?.Position ?? new MapCoordinates(args.WorldAABB.Center, args.MapId);
        var eyeRotation = args.Viewport.Eye?.Rotation ?? Angle.Zero;
        Placement.AvoidOverlap = system.Settings.DamageAvoidOverlap;
        for (var groupIndex = 0; groupIndex < system.Groups.Count; groupIndex++)
        {
            var group = system.Groups[groupIndex];
            if (!group.IsVisible || group.Alpha <= 0)
                continue;

            NumberAnchor? anchor = null;
            if (!group.Source.IsValid() || !_anchors.TryGetValue(group.Source, out anchor))
            {
                anchor = null;
                if (CanDrawGroup(system, group, args.MapId, viewer, out var position) &&
                    args.WorldBounds.Contains(position.Position))
                {
                    var top = GetAnchor(group, position, matrix, eyeRotation);
                    var center = Vector2.Transform(position.Position, matrix);
                    var priority = SourcePriority(group.Source, viewer, position);
                    anchor = new NumberAnchor(top, center.Y * 2 - top.Y, priority);
                }

                if (group.Source.IsValid())
                    _anchors[group.Source] = anchor;
            }

            if (anchor is { } point)
                _numbers.Add(new NumberGroup(group, point, groupIndex));
        }

        // Сначала оставляем место новым событиям. У старых групп сохраняем анимированное смещение.
        _numbers.Sort(static (a, b) =>
        {
            var priority = a.Anchor.Priority.CompareTo(b.Anchor.Priority);
            return priority != 0 ? priority : b.Order.CompareTo(a.Order);
        });
        foreach (var item in _numbers)
        {
            renderer.DrawGroup(system.Settings, Placement, args.ScreenHandle, item.Group, item.Anchor.Top, numberScale, args.ViewportBounds, item.Anchor.Bottom);
        }
    }

    /// <summary>
    /// Проверяет карту и видимость группы из текущей точки наблюдения viewport, включая удалённый источник с сохранённой позицией.
    /// </summary>
    private bool CanDrawGroup(SunriseFloatingPopupSystem system, SunriseFloatingPopupSystem.PopupGroup group,
        MapId map,
        MapCoordinates viewer,
        out MapCoordinates position)
    {
        position = default;
        if (viewer.MapId != map || !system.TryGetGroupPosition(group, map, out position))
            return false;

        _occlusionSource = group.Source;
        var distance = Vector2.Distance(viewer.Position, position.Position);
        return _examine.InRangeUnOccluded(viewer, position, distance, _ignoreOccluder);
    }

    private Vector2 GetAnchor(SunriseFloatingPopupSystem.PopupGroup group,
        MapCoordinates position,
        Matrix3x2 worldToScreen,
        Angle eyeRotation)
    {
        var bounds = new Box2Rotated(Box2.CenteredAround(position.Position, new Vector2(1f, group.LastWorldHalfHeight * 2f)));
        if (_xformQuery.TryGetComponent(group.Source, out var transform) && transform.MapID == position.MapId &&
            transform.MapID != MapId.Nullspace && _spriteQuery.TryGetComponent(group.Source, out var sprite) && sprite.Visible)
        {
            var rotation = _transform.GetWorldRotation(transform);
            bounds = _sprite.CalculateBounds((group.Source, sprite), position.Position, rotation, eyeRotation);
            if (bounds.Box.Height > 0)
                group.LastWorldHalfHeight = bounds.Box.Height * 0.5f;
        }

        return ProjectTopCenter(bounds, worldToScreen);
    }
}
