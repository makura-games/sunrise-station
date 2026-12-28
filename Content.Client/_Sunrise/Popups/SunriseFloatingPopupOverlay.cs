using System.Numerics;
using Content.Client.DoAfter;
using Content.Client.Outline;
using Content.Client.UserInterface.Systems.Chat;
using Content.Shared.Examine;
using Content.Shared.Interaction;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.Player;
using Robust.Client.UserInterface;
using Robust.Shared;
using Robust.Shared.Configuration;
using Robust.Shared.Enums;
using Robust.Shared.Map;
using Robust.Shared.Utility;

namespace Content.Client._Sunrise.Popups;

/// <summary>
/// Рисует текст и числовые плашки с учётом камеры, карты и препятствий.
/// </summary>
public sealed partial class SunriseFloatingPopupOverlay : Overlay
{
    private readonly SunrisePopupSystem _system;
    private readonly IConfigurationManager _config;
    private readonly IUserInterfaceManager _ui;
    private ChatUIController? _chat;
    private readonly IPlayerManager _player;
    private readonly SpriteSystem _sprite;
    private readonly SharedTransformSystem _transform;
    private readonly ExamineSystemShared _examine;
    private readonly EntityQuery<SpriteComponent> _spriteQuery;
    private readonly EntityQuery<TransformComponent> _xformQuery;
    private readonly SharedInteractionSystem.Ignored _ignoreOccluder;
    internal readonly SunrisePopupPlacement Placement = new();
    private readonly InteractionOutlineSystem _outline;
    private EntityUid _occlusionSource;

    public override OverlaySpace Space => OverlaySpace.ScreenSpace;

    public SunriseFloatingPopupOverlay(
        IEntityManager entities,
        SunrisePopupSystem system,
        IConfigurationManager config,
        IUserInterfaceManager ui,
        IPlayerManager player)
    {
        _system = system;
        _config = config;
        _ui = ui;
        _player = player;
        _outline = entities.System<InteractionOutlineSystem>();
        _sprite = entities.System<SpriteSystem>();
        _transform = entities.System<SharedTransformSystem>();
        _examine = entities.System<ExamineSystemShared>();
        _spriteQuery = entities.GetEntityQuery<SpriteComponent>();
        _xformQuery = entities.GetEntityQuery<TransformComponent>();
        _ignoreOccluder = IgnoreOccluder;
        ZIndex = 100;
    }

    internal float UiScale
    {
        get
        {
            var scale = _config.GetCVar(CVars.DisplayUIScale);
            return scale > 0 ? scale : _ui.DefaultUIScale;
        }
    }

    protected override bool BeforeDraw(in OverlayDrawArgs args)
    {
        if (args.ViewportControl != null)
        {
            foreach (var layer in _system.Layers)
            {
                if (layer.HasContent)
                    return true;
            }
        }

        return false;
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        if (args.ViewportControl == null)
            return;

        var matrix = args.ViewportControl.GetWorldToScreenMatrix();
        var viewer = args.Viewport.Eye?.Position ?? new MapCoordinates(args.WorldAABB.Center, args.MapId);
        var handle = args.ScreenHandle;
        Placement.Clear();
        if (_system.DoAfterBars is { } bars)
            ReserveDoAfters(bars.GetPopupBounds(args.Viewport), args.MapId, viewer, matrix, args.ViewportBounds);
        if (args.ViewportControl == _ui.MainViewport)
        {
            _chat ??= _ui.GetUIController<ChatUIController>();
            _chat.ReserveSpeechBubbles(Placement);
        }

        var previous = handle.GetTransform();
        handle.SetTransform(Matrix3x2.Identity);
        handle.UseShader(null);
        foreach (var layer in _system.Layers)
        {
            if (layer.HasContent)
                layer.Draw(args, matrix);
        }
        handle.SetTransform(previous);
    }

    public bool CanDrawSource(EntityUid source, MapId map, MapCoordinates viewer, out MapCoordinates position)
    {
        position = default;
        if (viewer.MapId != map || !_system.TryGetSourcePosition(source, map, out position))
            return false;

        _occlusionSource = source;
        var distance = Vector2.Distance(viewer.Position, position.Position);
        return _examine.InRangeUnOccluded(viewer, position, distance, _ignoreOccluder);
    }

    /// <summary>
    /// Проецирует границы спрайта в экран и выбирает верхнюю середину; без спрайта используется половина тайла.
    /// </summary>
    public Vector2 GetAnchor(EntityUid source, Vector2 worldPosition, Matrix3x2 worldToScreen, Angle eyeRotation, MapId? map = null)
    {
        var bounds = new Box2Rotated(Box2.CenteredAround(worldPosition, Vector2.One));
        if (_xformQuery.TryGetComponent(source, out var transform) && transform.MapID != MapId.Nullspace &&
            (map == null || transform.MapID == map) && _spriteQuery.TryGetComponent(source, out var sprite) && sprite.Visible)
        {
            var rotation = _transform.GetWorldRotation(transform);
            bounds = _sprite.CalculateBounds((source, sprite), worldPosition, rotation, eyeRotation);
        }

        return ProjectTopCenter(bounds, worldToScreen);
    }

    private static Vector2 ProjectTopCenter(Box2Rotated bounds, Matrix3x2 worldToScreen)
    {
        var bottomLeft = Vector2.Transform(bounds.BottomLeft, worldToScreen);
        var bottomRight = Vector2.Transform(bounds.BottomRight, worldToScreen);
        var topLeft = Vector2.Transform(bounds.TopLeft, worldToScreen);
        var topRight = Vector2.Transform(bounds.TopRight, worldToScreen);
        var min = Vector2.Min(Vector2.Min(bottomLeft, bottomRight), Vector2.Min(topLeft, topRight));
        var max = Vector2.Max(Vector2.Max(bottomLeft, bottomRight), Vector2.Max(topLeft, topRight));
        return new Vector2((min.X + max.X) / 2, min.Y);
    }

    internal int SourcePriority(EntityUid? source, MapCoordinates viewer, MapCoordinates position)
    {
        if (source != null && source == _player.LocalEntity)
            return 0;
        if (source != null && source == _outline.PopupTarget)
            return 1;

        // В пределах досягаемости порядок не меняется при каждом шаге игроков.
        return Vector2.DistanceSquared(viewer.Position, position.Position) <= SharedInteractionSystem.InteractionRangeSquared
            ? 2 : 3;
    }

    internal void ReserveDoAfters(IReadOnlyList<DoAfterOverlay.PopupObstacle> bars, MapId map,
        MapCoordinates viewer, Matrix3x2 matrix, UIBox2 screen)
    {
        EntityUid? last = null;
        var visible = false;
        for (var i = 0; i < bars.Count; i++)
        {
            var bar = bars[i];
            var bounds = bar.Project(matrix);
            if (!screen.Intersects(bounds))
                continue;

            // Полосы одного исполнителя идут подряд. Проверяем видимость один раз на всю группу.
            if (last != bar.Source)
            {
                last = bar.Source;
                visible = _spriteQuery.TryGetComponent(bar.Source, out var sprite) && sprite.Visible &&
                    CanDrawSource(bar.Source, map, viewer, out _);
            }

            if (visible)
                Placement.Reserve(bounds);
        }
    }

    private bool IgnoreOccluder(EntityUid entity)
    {
        return entity == _occlusionSource || entity == _player.LocalEntity;
    }
}
