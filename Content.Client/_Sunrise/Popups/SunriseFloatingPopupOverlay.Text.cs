using System.Numerics;
using Content.Client.Popups;
using Robust.Client.Graphics;
using Robust.Shared.Map;

namespace Content.Client._Sunrise.Popups;

public sealed partial class SunriseFloatingPopupOverlay
{
    // У обычных сообщений точка наблюдения по-прежнему определяется локальным игроком.
    internal MapCoordinates GetTextViewer(in OverlayDrawArgs args)
    {
        return _player.LocalEntity is { } player
            ? _transform.GetMapCoordinates(player)
            : new MapCoordinates(args.WorldAABB.Center, args.MapId);
    }

    internal bool TryGetTextAnchor(PopupSystem.WorldPopupLabel label, in OverlayDrawArgs args,
        MapCoordinates viewer, Matrix3x2 matrix, out Vector2 anchor, out float below, out int priority)
    {
        anchor = default;
        below = 0;
        priority = 0;
        MapCoordinates position;
        // После удаления объекта остаётся исходная точка сообщения, как у ванильной плашки.
        if (label.Source is { } source && _xformQuery.HasComponent(source))
        {
            if (!_system.TryGetSourcePosition(source, args.MapId, out position))
                return false;
        }
        else
            position = _transform.ToMapCoordinates(label.InitialPos);

        if (position.MapId != args.MapId || viewer.MapId != args.MapId ||
            !args.WorldBounds.Contains(position.Position))
            return false;

        _occlusionSource = label.Source ?? label.InitialPos.EntityId;
        var distance = Vector2.Distance(viewer.Position, position.Position);
        if (!_examine.InRangeUnOccluded(viewer, position, distance, _ignoreOccluder))
            return false;

        var center = Vector2.Transform(position.Position, matrix);
        anchor = label.Source is { } entity
            ? GetAnchor(entity, position.Position, matrix, args.Viewport.Eye?.Rotation ?? Angle.Zero, args.MapId)
            : center;
        below = center.Y * 2 - anchor.Y;
        priority = SourcePriority(label.Source, viewer, position);
        return true;
    }
}
