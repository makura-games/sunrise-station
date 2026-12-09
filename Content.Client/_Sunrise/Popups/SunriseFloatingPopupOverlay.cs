using System.Numerics;
using System.Text;
using Content.Shared.Examine;
using Content.Shared.Interaction;
using Content.Shared._Sunrise.Popups;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.Player;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface;
using Robust.Shared;
using Robust.Shared.Configuration;
using Robust.Shared.Enums;
using Robust.Shared.Map;

namespace Content.Client._Sunrise.Popups;

/// <summary>
/// Рисует числовые плашки над границами спрайта с учётом камеры, карты и препятствий.
/// </summary>
public sealed partial class SunriseFloatingPopupOverlay : Overlay
{
    private readonly SunriseFloatingPopupSystem _system;
    private readonly IConfigurationManager _config;
    private readonly IUserInterfaceManager _ui;
    private readonly IPlayerManager _player;
    private readonly SpriteSystem _sprite;
    private readonly SharedTransformSystem _transform;
    private readonly ExamineSystemShared _examine;
    private readonly EntityQuery<SpriteComponent> _spriteQuery;
    private readonly EntityQuery<TransformComponent> _xformQuery;
    private readonly SharedInteractionSystem.Ignored _ignoreOccluder;
    private readonly Font _font;

    private static readonly Color Background = Color.FromHex("#12161F");
    private const float AnchorGap = 10;
    private const float PaddingX = 7;
    private const float IconTextGap = 5;
    private const float IconSize = 16;
    private const float MinWidth = 56;
    private const float CornerCut = 3;

    private readonly Dictionary<EntityUid, Vector2?> _anchors = new();
    private readonly Vector2[] _panelVertices = new Vector2[8];
    private readonly Vector2[] _borderVertices = new Vector2[18];
    private readonly Vector2[] _lineVertices = new Vector2[4];
    private EntityUid _occlusionSource;

    public override OverlaySpace Space => OverlaySpace.ScreenSpace;

    public SunriseFloatingPopupOverlay(
        IEntityManager entities,
        SunriseFloatingPopupSystem system,
        IResourceCache resources,
        IConfigurationManager config,
        IUserInterfaceManager ui,
        IPlayerManager player)
    {
        _system = system;
        _config = config;
        _ui = ui;
        _player = player;
        _sprite = entities.System<SpriteSystem>();
        _transform = entities.System<SharedTransformSystem>();
        _examine = entities.System<ExamineSystemShared>();
        _spriteQuery = entities.GetEntityQuery<SpriteComponent>();
        _xformQuery = entities.GetEntityQuery<TransformComponent>();
        _ignoreOccluder = IgnoreOccluder;
        _font = new VectorFont(resources.GetResource<FontResource>("/Fonts/NotoSans/NotoSans-Bold.ttf"), 15);
        ZIndex = 100;
    }

    protected override bool BeforeDraw(in OverlayDrawArgs args)
    {
        return _system.Groups.Count != 0 && args.ViewportControl != null;
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        if (args.ViewportControl == null)
            return;

        var uiScale = _config.GetCVar(CVars.DisplayUIScale);
        if (uiScale <= 0)
            uiScale = _ui.DefaultUIScale;

        var matrix = args.ViewportControl.GetWorldToScreenMatrix();
        var viewer = args.Viewport.Eye?.Position ?? new MapCoordinates(args.WorldAABB.Center, args.MapId);
        var eyeRotation = args.Viewport.Eye?.Rotation ?? Angle.Zero;
        var handle = args.ScreenHandle;
        _anchors.Clear();
        handle.SetTransform(Matrix3x2.Identity);
        handle.UseShader(null);
        try
        {
            for (var groupIndex = 0; groupIndex < _system.Groups.Count; groupIndex++)
            {
                var group = _system.Groups[groupIndex];
                Vector2? anchor = null;
                if (!group.Source.IsValid() || !_anchors.TryGetValue(group.Source, out anchor))
                {
                    anchor = null;
                    if (CanDrawGroup(group, args.MapId, viewer, out var position) &&
                        args.WorldBounds.Contains(position.Position))
                        anchor = GetAnchor(group, position.Position, matrix, eyeRotation);

                    if (group.Source.IsValid())
                        _anchors[group.Source] = anchor;
                }

                if (anchor is not { } point || group.Alpha <= 0)
                    continue;

                DrawGroup(handle, group, point, uiScale);
            }
        }
        finally
        {
            handle.UseShader(null);
            handle.SetTransform(Matrix3x2.Identity);
            _anchors.Clear();
        }
    }

    /// <summary>
    /// Проверяет карту и видимость группы из текущей точки наблюдения viewport, включая удалённый источник с сохранённой позицией.
    /// </summary>
    private bool CanDrawGroup(SunriseFloatingPopupSystem.PopupGroup group,
        MapId map,
        MapCoordinates viewer,
        out MapCoordinates position)
    {
        position = default;
        if (viewer.MapId != map || !_system.TryGetGroupPosition(group, map, out position))
            return false;

        _occlusionSource = group.Source;
        var distance = Vector2.Distance(viewer.Position, position.Position);
        return _examine.InRangeUnOccluded(viewer, position, distance, _ignoreOccluder);
    }

    /// <summary>
    /// Проверяет карту и видимость источника из текущей точки наблюдения viewport.
    /// </summary>
    public bool CanDrawSource(EntityUid source, MapId map, MapCoordinates viewer, out MapCoordinates position)
    {
        position = default;
        if (viewer.MapId != map || !_system.TryGetSourcePosition(source, map, out position))
            return false;

        _occlusionSource = source;
        var distance = Vector2.Distance(viewer.Position, position.Position);
        return _examine.InRangeUnOccluded(viewer, position, distance, _ignoreOccluder);
    }

    private Vector2 GetAnchor(SunriseFloatingPopupSystem.PopupGroup group,
        Vector2 worldPosition,
        Matrix3x2 worldToScreen,
        Angle eyeRotation)
    {
        var bounds = new Box2Rotated(Box2.CenteredAround(worldPosition, new Vector2(1f, group.LastWorldHalfHeight * 2f)));
        if (group.Source.IsValid() && _spriteQuery.TryGetComponent(group.Source, out var sprite) && sprite.Visible)
        {
            var (_, rotation) = _transform.GetWorldPositionRotation(_xformQuery.GetComponent(group.Source));
            bounds = _sprite.CalculateBounds((group.Source, sprite), worldPosition, rotation, eyeRotation);
            if (bounds.Box.Height > 0)
                group.LastWorldHalfHeight = bounds.Box.Height * 0.5f;
        }

        return ProjectTopCenter(bounds, worldToScreen);
    }

    /// <summary>
    /// Проецирует границы спрайта в экран и выбирает верхнюю середину; без спрайта используется половина тайла.
    /// </summary>
    public Vector2 GetAnchor(EntityUid source, Vector2 worldPosition, Matrix3x2 worldToScreen, Angle eyeRotation)
    {
        var bounds = new Box2Rotated(Box2.CenteredAround(worldPosition, Vector2.One));
        if (_spriteQuery.TryGetComponent(source, out var sprite) && sprite.Visible)
        {
            var (_, rotation) = _transform.GetWorldPositionRotation(_xformQuery.GetComponent(source));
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

    private bool IgnoreOccluder(EntityUid entity)
    {
        return entity == _occlusionSource || entity == _player.LocalEntity;
    }

    private void DrawGroup(DrawingHandleScreen handle,
        SunriseFloatingPopupSystem.PopupGroup group,
        Vector2 anchor,
        float uiScale)
    {
        var scale = uiScale * group.Scale;
        var alpha = group.Alpha;
        var borderThickness = MathF.Max(1f, scale);
        var zeroMetrics = _font.GetCharMetrics(new Rune('0'), uiScale);
        var ascent = _font.GetAscent(uiScale);
        var visualCenterOffset = zeroMetrics is { } metrics
            ? (ascent - metrics.BearingY * 0.5f) * group.Scale
            : _font.GetHeight(uiScale) * group.Scale * 0.5f;

        for (var i = 0; i < group.Rows.Count; i++)
        {
            if (!group.IsRowVisible(i))
                continue;

            var row = group.Rows[i];
            var dimensions = handle.GetDimensions(_font, row.Text, uiScale) * group.Scale;
            var hasIcon = row.Icon != null || row.Style.Glyph != SunriseFloatingPopupGlyph.None;
            var contentWidth = dimensions.X + (hasIcon ? (IconSize + IconTextGap) * scale : 0);
            var width = MathF.Max(MinWidth * scale, contentWidth + PaddingX * 2 * scale);
            var height = SunriseFloatingPopupSystem.RowHeight * scale;
            var lift = group.Offset + (group.Rows.Count - 1 - i) * SunriseFloatingPopupSystem.RowStride;
            var bottom = anchor.Y - (AnchorGap + lift) * uiScale;
            var left = MathF.Round(anchor.X - width / 2);
            var top = MathF.Round(bottom - height);
            var rect = new UIBox2(left, top, left + MathF.Round(width), top + MathF.Round(height));
            var cut = CornerCut * scale;
            var inner = new UIBox2(rect.Left + borderThickness,
                rect.Top + borderThickness,
                rect.Right - borderThickness,
                rect.Bottom - borderThickness);
            var innerCut = MathF.Max(0, cut - borderThickness * 0.414f);
            var accent = row.Style.AccentColor.WithAlpha(alpha);

            DrawCutRect(handle, inner, Background.WithAlpha(alpha * 0.92f), innerCut);
            DrawCutBorder(handle, rect, inner, row.Style.AccentColor.WithAlpha(alpha * 0.85f), cut, innerCut);

            var contentX = rect.Left + (rect.Width - contentWidth) / 2;
            if (hasIcon)
            {
                var iconSize = IconSize * scale;
                var iconPosition = new Vector2(MathF.Round(contentX),
                    MathF.Round(rect.Top + (rect.Height - iconSize) / 2));
                if (row.Icon is { } icon)
                    handle.DrawTextureRect(icon,
                        UIBox2.FromDimensions(iconPosition, new Vector2(iconSize)),
                        Color.White.WithAlpha(alpha));
                else
                    DrawGlyph(handle, row.Style.Glyph, iconPosition, IconSize / 12f * scale, accent);

                contentX += (IconSize + IconTextGap) * scale;
            }

            var textPosition = new Vector2(contentX, rect.Top + rect.Height / 2 - visualCenterOffset);
            // Масштаб шрифта — ключ атласа глифов. Анимацию выполняем матрицей, не создавая атлас на каждый кадр.
            handle.SetTransform(Matrix3x2.CreateScale(group.Scale, textPosition));
            try
            {
                handle.DrawString(_font,
                    textPosition,
                    row.Text,
                    uiScale,
                    Color.White.WithAlpha(alpha),
                    TextOutline.Default with { Color = Color.Black.WithAlpha(alpha) });
            }
            finally
            {
                handle.SetTransform(Matrix3x2.Identity);
            }
        }
    }

    private void DrawCutRect(DrawingHandleScreen handle, UIBox2 rect, Color color, float cut)
    {
        FillCutVertices(_panelVertices, rect, cut);
        handle.DrawPrimitives(DrawPrimitiveTopology.TriangleFan, _panelVertices, color);
    }

    private void DrawCutBorder(DrawingHandleScreen handle,
        UIBox2 outer,
        UIBox2 inner,
        Color color,
        float outerCut,
        float innerCut)
    {
        FillCutVertices(_panelVertices, outer, outerCut);
        for (var i = 0; i < 8; i++)
            _borderVertices[i * 2] = _panelVertices[i];

        FillCutVertices(_panelVertices, inner, innerCut);
        for (var i = 0; i < 8; i++)
            _borderVertices[i * 2 + 1] = _panelVertices[i];

        _borderVertices[16] = _borderVertices[0];
        _borderVertices[17] = _borderVertices[1];
        handle.DrawPrimitives(DrawPrimitiveTopology.TriangleStrip, _borderVertices, color);
    }

    private static void FillCutVertices(Vector2[] target, UIBox2 rect, float cut)
    {
        target[0] = new Vector2(rect.Left + cut, rect.Top);
        target[1] = new Vector2(rect.Right - cut, rect.Top);
        target[2] = new Vector2(rect.Right, rect.Top + cut);
        target[3] = new Vector2(rect.Right, rect.Bottom - cut);
        target[4] = new Vector2(rect.Right - cut, rect.Bottom);
        target[5] = new Vector2(rect.Left + cut, rect.Bottom);
        target[6] = new Vector2(rect.Left, rect.Bottom - cut);
        target[7] = new Vector2(rect.Left, rect.Top + cut);
    }
}
