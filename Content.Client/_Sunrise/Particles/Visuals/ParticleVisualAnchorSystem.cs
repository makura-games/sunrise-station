using System.Numerics;
using Content.Shared._Sunrise.Particles;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.Utility;
using Robust.Shared.Graphics.RSI;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.Client._Sunrise.Particles;

/// <summary>
/// Вычисляет на спрайтах сущностей точки привязки частиц и геометрию эмиссии с учётом поворота камеры.
/// </summary>
public sealed partial class ParticleVisualAnchorSystem : EntitySystem
{
    [Dependency] private IEyeManager _eye = default!;
    [Dependency] private SpriteSystem _sprite = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private EntityQuery<SpriteComponent> _spriteQuery = default!;

    /// <summary>Размер условного спрайта, если у сущности его нет.</summary>
    private const float FallbackHeight = 1f;
    private const float MinimumUsableWidth = 0.05f;
    private const float MinimumUsableHeight = 0.05f;
    private const float MinimumAxisMagnitude = 0.0001f;

    // Сдвиг точки привязки в сторону взгляда, в долях ширины спрайта.
    private const float HeadForwardFactor = 0.05f;
    private const float EyesSouthForwardFactor = 0.02f;
    private const float EyesSideForwardFactor = 0.07f;
    private const float EyesNorthForwardFactor = 0.14f;
    private const float MouthSouthForwardFactor = 0.04f;
    private const float MouthSideForwardFactor = 0.11f;
    private const float MouthNorthForwardFactor = 0.2f;
    private const float HandsForwardFactor = 0.22f;

    // Положение кончика предмета в долях размера спрайта.
    private const float ItemTipHorizontalFactor = 0.859375f;
    private const float ItemTipVerticalFactor = 0.890625f;

    /// <summary>
    /// Возвращает прямоугольник эмиссии по границам спрайта: смещение центра в мире и полуразмеры на экране.
    /// </summary>
    public bool TryGetEmissionBox(
        EntityUid source,
        Vector2 localOffset,
        float coverage,
        out Vector2 worldOffset,
        out Vector2 screenHalfExtents)
    {
        worldOffset = Vector2.Zero;
        screenHalfExtents = Vector2.Zero;

        if (!TryGetVisualBounds(source, out var coordinates, out var bounds))
            return false;

        var center = bounds.Center + bounds.Rotation.RotateVec(localOffset);
        worldOffset = center - coordinates.Position;

        var halfSize = new Vector2(bounds.Box.Width, bounds.Box.Height) * 0.5f;
        halfSize *= Math.Clamp(coverage, 0.05f, 1f);

        // Частицы симулируются в экранных координатах, поэтому учитывается и поворот камеры.
        var screenRotation = bounds.Rotation + _eye.CurrentEye.Rotation;
        var cos = MathF.Abs(MathF.Cos((float)screenRotation));
        var sin = MathF.Abs(MathF.Sin((float)screenRotation));
        screenHalfExtents = new Vector2(
            cos * halfSize.X + sin * halfSize.Y,
            sin * halfSize.X + cos * halfSize.Y);
        return true;
    }

    /// <summary>
    /// Находит точку на краю спрайта со стороны заданной мировой позиции.
    /// </summary>
    /// <param name="inset">Положение точки между центром спрайта (0) и его краем (1).</param>
    public Vector2 GetVisualEdgeOffset(EntityUid source, Vector2 towardWorldPosition, float inset = 0.82f)
    {
        if (!TryGetVisualBounds(source, out var coordinates, out var bounds))
            return Vector2.Zero;

        var localToward = bounds.Origin
            + (-bounds.Rotation).RotateVec(towardWorldPosition - bounds.Origin);
        var localCenter = bounds.Box.Center;
        var direction = localToward - localCenter;
        if (direction.LengthSquared() < ParticleSystem.MinDirectionLengthSquared)
            direction = Vector2.UnitY;

        var halfSize = new Vector2(bounds.Box.Width, bounds.Box.Height) * 0.5f;
        var scaleX = MathF.Abs(direction.X) > MinimumAxisMagnitude
            ? halfSize.X / MathF.Abs(direction.X)
            : float.PositiveInfinity;
        var scaleY = MathF.Abs(direction.Y) > MinimumAxisMagnitude
            ? halfSize.Y / MathF.Abs(direction.Y)
            : float.PositiveInfinity;
        var edgeScale = MathF.Min(scaleX, scaleY) * Math.Clamp(inset, 0f, 1f);
        var localPoint = localCenter + direction * edgeScale;
        var worldPoint = bounds.Origin + bounds.Rotation.RotateVec(localPoint - bounds.Origin);
        return worldPoint - coordinates.Position;
    }

    /// <summary>
    /// Переводит мировое направление в угол эмиссии, где ноль направлен вверх по экрану.
    /// </summary>
    public Angle GetEmitAngle(Vector2 worldDirection)
    {
        if (worldDirection.LengthSquared() < ParticleSystem.MinDirectionLengthSquared)
            return Angle.Zero;

        return new Angle(ParticleSystem.WorldDirectionToEmitAngle(worldDirection, (float)_eye.CurrentEye.Rotation));
    }

    /// <summary>
    /// Возвращает смещение точки привязки от центра сущности с учётом размера, поворота и направления спрайта.
    /// </summary>
    public Vector2 GetOffset(EntityUid source, ParticleVisualAnchor anchor, float lateralOffset = 0f)
    {
        var width = FallbackHeight;
        var height = FallbackHeight;
        var left = -FallbackHeight * 0.5f;
        var bottom = -FallbackHeight * 0.5f;
        SpriteComponent? sprite = null;
        if (!TerminatingOrDeleted(source) && _spriteQuery.TryComp(source, out sprite))
        {
            var bounds = _sprite.GetLocalBounds((source, sprite));
            if (bounds.Width > MinimumUsableWidth)
            {
                width = bounds.Width;
                left = bounds.Left;
            }

            if (bounds.Height > MinimumUsableHeight)
            {
                height = bounds.Height;
                bottom = bounds.Bottom;
            }
        }

        var localOffset = GetLocalAnchorOffset(anchor, left, bottom, width, height, lateralOffset);
        var offset = TransformLocalOffset(source, sprite, localOffset);

        var facing = GetFacingDirection(source, sprite);
        var forwardFactor = GetForwardFactor(anchor, facing);

        if (forwardFactor > 0f)
        {
            var screenOffset = GetFacingScreenDirection(facing, sprite) * width * forwardFactor;
            offset += (-_eye.CurrentEye.Rotation).RotateVec(screenOffset);
        }

        return offset;
    }

    /// <summary>
    /// Возвращает смещение точки привязки для условного спрайта, если сущности нет на клиенте.
    /// </summary>
    public Vector2 GetFallbackOffset(ParticleVisualAnchor anchor, float lateralOffset = 0f)
    {
        var localOffset = GetLocalAnchorOffset(
            anchor,
            -FallbackHeight * 0.5f,
            -FallbackHeight * 0.5f,
            FallbackHeight,
            FallbackHeight,
            lateralOffset);
        var eyeRotation = _eye.CurrentEye.Rotation;
        var offset = (-eyeRotation).RotateVec(localOffset);
        var forwardFactor = GetForwardFactor(anchor, Direction.South);

        if (forwardFactor > 0f)
        {
            var screenOffset = Direction.South.ToVec() * FallbackHeight * forwardFactor;
            offset += (-eyeRotation).RotateVec(screenOffset);
        }

        return offset;
    }

    /// <summary>
    /// Возвращает направление кадра RSI, которым сейчас нарисована сущность.
    /// </summary>
    public Direction GetFacingDirection(EntityUid source)
    {
        SpriteComponent? sprite = null;
        if (!TerminatingOrDeleted(source))
            _spriteQuery.TryComp(source, out sprite);

        return GetFacingDirection(source, sprite);
    }

    /// <summary>
    /// Переводит смещение из координат спрайта в мировые.
    /// </summary>
    public Vector2 TransformLocalOffset(EntityUid source, Vector2 localOffset)
    {
        SpriteComponent? sprite = null;
        if (!TerminatingOrDeleted(source))
            _spriteQuery.TryComp(source, out sprite);

        return TransformLocalOffset(source, sprite, localOffset);
    }

    private Vector2 TransformLocalOffset(EntityUid source, SpriteComponent? sprite, Vector2 localOffset)
    {
        if (sprite == null)
            return (-_eye.CurrentEye.Rotation).RotateVec(localOffset);

        // SpriteComponent.Rotation поворачивает, например, лежащего персонажа.
        var spriteOffset = sprite.Offset + sprite.Rotation.RotateVec(localOffset);
        if (sprite.NoRotation)
            return (-_eye.CurrentEye.Rotation).RotateVec(spriteOffset);

        var rotation = _transform.GetWorldRotation(source);
        // Повторяет SpriteSystem.Render: такой спрайт рисуется повёрнутым к ближайшей стороне света экрана.
        if (sprite.SnapCardinals)
            rotation -= (rotation + _eye.CurrentEye.Rotation).Reduced().FlipPositive().RoundToCardinalAngle();

        return rotation.RotateVec(spriteOffset);
    }

    /// <summary>
    /// Возвращает направление взгляда сущности в мировых координатах, как оно выглядит на экране.
    /// </summary>
    public Vector2 GetFacingWorldDirection(EntityUid source)
    {
        if (TerminatingOrDeleted(source))
            return Vector2.Zero;

        _spriteQuery.TryComp(source, out var sprite);
        var facing = GetFacingDirection(source, sprite);
        var screenDirection = GetFacingScreenDirection(facing, sprite);
        return (-_eye.CurrentEye.Rotation).RotateVec(screenDirection);
    }

    /// <summary>
    /// Возвращает направление вверх по экрану в мировых координатах.
    /// </summary>
    public Vector2 GetScreenUpWorldDirection()
    {
        return (-_eye.CurrentEye.Rotation).RotateVec(Vector2.UnitY);
    }

    private Direction GetFacingDirection(EntityUid source, SpriteComponent? sprite)
    {
        if (TerminatingOrDeleted(source))
            return Direction.South;

        var directionType = GetDirectionType(sprite);
        if (sprite is { EnableDirectionOverride: true })
            return sprite.DirectionOverride.Convert(directionType).Convert();

        var screenAngle = (_transform.GetWorldRotation(source) + _eye.CurrentEye.Rotation)
            .Reduced()
            .FlipPositive();
        return SpriteComponent.Layer.GetDirection(directionType, screenAngle).Convert();
    }

    private static Vector2 GetFacingScreenDirection(Direction facing, SpriteComponent? sprite)
    {
        var direction = facing.ToVec();

        // Поворот спрайта применяется уже после выбора кадра RSI.
        return sprite == null
            ? direction
            : sprite.Rotation.RotateVec(direction);
    }

    private static float GetForwardFactor(ParticleVisualAnchor anchor, Direction facing)
    {
        return anchor switch
        {
            ParticleVisualAnchor.Head => HeadForwardFactor,
            ParticleVisualAnchor.Eyes => facing switch
            {
                Direction.North or Direction.NorthEast or Direction.NorthWest => EyesNorthForwardFactor,
                Direction.South => EyesSouthForwardFactor,
                _ => EyesSideForwardFactor,
            },
            ParticleVisualAnchor.Mouth => facing switch
            {
                Direction.North or Direction.NorthEast or Direction.NorthWest => MouthNorthForwardFactor,
                Direction.South => MouthSouthForwardFactor,
                _ => MouthSideForwardFactor,
            },
            ParticleVisualAnchor.Hands => HandsForwardFactor,
            _ => 0f,
        };
    }

    private static float GetHeightFactor(ParticleVisualAnchor anchor)
    {
        return anchor switch
        {
            ParticleVisualAnchor.Head => 0.9f,
            ParticleVisualAnchor.Eyes => 0.84f,
            ParticleVisualAnchor.Mouth => 0.76f,
            ParticleVisualAnchor.Hands => 0.58f,
            ParticleVisualAnchor.Feet => 0.08f,
            ParticleVisualAnchor.ItemTip => ItemTipVerticalFactor,
            _ => 0.5f,
        };
    }

    private static Vector2 GetLocalAnchorOffset(
        ParticleVisualAnchor anchor,
        float left,
        float bottom,
        float width,
        float height,
        float lateralOffset)
    {
        var horizontalPosition = anchor == ParticleVisualAnchor.ItemTip
            ? left + width * ItemTipHorizontalFactor + lateralOffset
            : lateralOffset;
        var verticalPosition = bottom + height * GetHeightFactor(anchor);
        return new Vector2(horizontalPosition, verticalPosition);
    }

    private RsiDirectionType GetDirectionType(SpriteComponent? sprite)
    {
        if (sprite == null)
            return RsiDirectionType.Dir4;

        var directionType = RsiDirectionType.Dir1;
        foreach (var spriteLayer in sprite.AllLayers)
        {
            if (spriteLayer is not SpriteComponent.Layer { Visible: true } layer)
                continue;

            var layerDirections = _sprite.LayerGetDirections(layer);
            if (layerDirections == RsiDirectionType.Dir8)
                return RsiDirectionType.Dir8;

            if (layerDirections == RsiDirectionType.Dir4)
                directionType = RsiDirectionType.Dir4;
        }

        // Сущность с одним кадром всё равно куда-то смотрит, и привязанным эффектам это направление нужно.
        return directionType == RsiDirectionType.Dir1
            ? RsiDirectionType.Dir4
            : directionType;
    }

    private bool TryGetVisualBounds(EntityUid source, out MapCoordinates coordinates, out Box2Rotated bounds)
    {
        coordinates = default;
        bounds = default;

        if (TerminatingOrDeleted(source) || !_spriteQuery.TryComp(source, out var sprite))
            return false;

        coordinates = _transform.GetMapCoordinates(source);
        bounds = _sprite.CalculateBounds(
            (source, sprite),
            coordinates.Position,
            _transform.GetWorldRotation(source),
            _eye.CurrentEye.Rotation);
        return bounds.Box.Width > MinimumUsableWidth && bounds.Box.Height > MinimumUsableHeight;
    }
}
