using System.Numerics;
using Content.Shared._Sunrise.VentCraw.Components;
using Content.Shared.Atmos;
using Content.Shared.Atmos.Components;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.Player;
using Robust.Shared.Enums;

namespace Content.Client._Sunrise.VentCraw;

/// <summary>Показывает местному игроку его персонажа в уменьшенном виде на оси трубы.</summary>
public sealed partial class VentCrawOverlay : Overlay
{
    [Dependency] private IEntityManager _entities = default!;
    [Dependency] private IPlayerManager _player = default!;

    private readonly SharedTransformSystem _transform;

    public override OverlaySpace Space => OverlaySpace.ScreenSpace;

    public VentCrawOverlay()
    {
        IoCManager.InjectDependencies(this);
        _transform = _entities.System<SharedTransformSystem>();
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        if (args.ViewportControl is not { } viewport ||
            _player.LocalEntity is not { } player ||
            !_entities.TryGetComponent<EyeComponent>(player, out var eye) || args.Viewport.Eye != eye.Eye ||
            !_entities.TryGetComponent<SpriteComponent>(player, out var sprite) ||
            !_entities.TryGetComponent<BeingVentCrawComponent>(player, out var passenger) ||
            !_entities.TryGetComponent<VentCrawHolderComponent>(passenger.Holder, out var holder) ||
            !_entities.TryGetComponent<TransformComponent>(passenger.Holder, out var xform) ||
            !_entities.TryGetComponent<TransformComponent>(holder.CurrentTube, out var tube) ||
            xform.GridUid is not { } grid || xform.ParentUid != grid || tube.ParentUid != grid)
            return;

        var position = GetMarkerPosition(xform.LocalPosition, tube.LocalPosition, holder);
        var matrix = _transform.GetWorldMatrix(grid) * viewport.GetWorldToScreenMatrix();
        var center = Vector2.Transform(position, matrix).Rounded();
        var (direction, scale) = GetSpriteView(matrix, holder.Direction);
        args.ScreenHandle.DrawEntity(player, center, new Vector2(scale), Angle.Zero, Angle.Zero, direction, sprite);
    }

    /// <summary>Проекция одного тайла задаёт масштаб спрайта и направление движения на экране.</summary>
    internal static (Direction Direction, float Scale) GetSpriteView(Matrix3x2 gridToScreen, PipeDirection direction)
    {
        var facing = direction == PipeDirection.None ? Direction.South : direction.ToDirection();
        var axis = Vector2.TransformNormal(facing.ToVec(), gridToScreen);
        var screenDirection = new Vector2(axis.X, -axis.Y).ToWorldAngle().GetCardinalDir();
        return (screenDirection, axis.Length() * 0.5f / EyeManager.PixelsPerMeter);
    }

    /// <summary>Учитывает смещение спрайта трубы и переход между слоями в коллекторе.</summary>
    internal static Vector2 GetMarkerPosition(Vector2 position, Vector2 center, VentCrawHolderComponent holder)
    {
        var offset = LayerOffset(holder.Layer);
        if (holder.NextTube == null || holder.NextLayer == holder.Layer || holder.Direction == PipeDirection.None)
            return position + offset;

        var axis = holder.Direction.ToDirection().ToVec();
        var progress = Math.Clamp(Vector2.Dot(position - center, axis), 0f, 1f);
        var next = LayerOffset(holder.NextLayer);
        var length = Vector2.Distance(offset, next);
        var distance = progress * (length + 1);
        return distance < length
            ? center + Vector2.Lerp(offset, next, distance / length)
            : center + next + axis * (distance - length);
    }

    private static Vector2 LayerOffset(AtmosPipeLayer layer) => layer switch
    {
        AtmosPipeLayer.Secondary => new Vector2(7f / 32),
        AtmosPipeLayer.Tertiary => new Vector2(-7f / 32),
        _ => Vector2.Zero,
    };
}
