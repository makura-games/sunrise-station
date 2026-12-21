using System.Numerics;
using System.Text;
using Content.Client.DoAfter;
using Content.Client.Outline;
using Content.Client.Popups;
using Content.Client.UserInterface.Systems.Chat;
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
using Robust.Shared.Utility;

namespace Content.Client._Sunrise.Popups;

/// <summary>
/// Рисует текст и числовые плашки с учётом камеры, карты и препятствий.
/// </summary>
public sealed partial class SunriseFloatingPopupOverlay : Overlay
{
    private readonly SunriseFloatingPopupSystem _system;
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
    private readonly Font _font;
    private readonly Font _minimalFont;
    private Font NumberFont => Settings.Theme == SunrisePopupTheme.Minimal ? _minimalFont : _font;
    internal SunrisePopupSettings Settings => _system.Settings;
    internal IReadOnlyList<PopupSystem.WorldPopupLabel> Actions => _system.Actions;
    internal SunrisePopupPresenter Presenter { get; }

    internal const float AnchorGap = 10;
    private static readonly Color Separator = Color.FromHex("#36353B");

    private readonly InteractionOutlineSystem _outline;
    private readonly record struct NumberAnchor(Vector2 Top, float Bottom, int Priority);
    private readonly record struct NumberGroup(SunriseFloatingPopupSystem.PopupGroup Group,
        NumberAnchor Anchor, int Order);
    private readonly Dictionary<EntityUid, NumberAnchor?> _anchors = new();
    private readonly List<NumberGroup> _numbers = new();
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
        _outline = entities.System<InteractionOutlineSystem>();
        _sprite = entities.System<SpriteSystem>();
        _frame = _sprite.Frame0(new SpriteSpecifier.Rsi(new("/Textures/Interface/Misc/progress_bar.rsi"), "icon"));
        _transform = entities.System<SharedTransformSystem>();
        _examine = entities.System<ExamineSystemShared>();
        _spriteQuery = entities.GetEntityQuery<SpriteComponent>();
        _xformQuery = entities.GetEntityQuery<TransformComponent>();
        _ignoreOccluder = IgnoreOccluder;
        _font = new VectorFont(resources.GetResource<FontResource>("/Fonts/Boxfont-round/Boxfont Round.ttf"), 14);
        _minimalFont = new VectorFont(resources.GetResource<FontResource>("/Fonts/NotoSans/NotoSans-Bold.ttf"), 13);
        Presenter = new SunrisePopupPresenter(this, entities.System<PopupSystem>(), resources);
        ZIndex = 100;
    }

    internal float NumberScale => UiScale * Settings.NumberScale;
    internal float TextScale => UiScale * Settings.TextScale;

    private float UiScale
    {
        get
        {
            var scale = _config.GetCVar(CVars.DisplayUIScale);
            return scale > 0 ? scale : _ui.DefaultUIScale;
        }
    }

    internal void Measure(SunriseFloatingPopupSystem.PopupGroup group, float uiScale)
    {
        group.Layout.Measure(group.Rows, NumberFont, uiScale, Settings);
    }

    protected override bool BeforeDraw(in OverlayDrawArgs args)
    {
        return (Settings.EnhancedDamage && _system.Groups.Count != 0 || Presenter.HasWorldText) &&
            args.ViewportControl != null;
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        if (args.ViewportControl == null)
            return;

        var numberScale = NumberScale;
        _system.UpdateLayoutScale(numberScale);

        var matrix = args.ViewportControl.GetWorldToScreenMatrix();
        var viewer = args.Viewport.Eye?.Position ?? new MapCoordinates(args.WorldAABB.Center, args.MapId);
        var eyeRotation = args.Viewport.Eye?.Rotation ?? Angle.Zero;
        var handle = args.ScreenHandle;
        _anchors.Clear();
        handle.SetTransform(Matrix3x2.Identity);
        handle.UseShader(null);
        try
        {
            Presenter.Clear();
            if (_system.DoAfterBars is { } bars)
                ReserveDoAfters(bars.GetPopupBounds(args.Viewport), args.MapId, viewer, matrix, args.ViewportBounds);
            if (args.ViewportControl == _ui.MainViewport)
            {
                _chat ??= _ui.GetUIController<ChatUIController>();
                _chat.ReserveSpeechBubbles(Presenter.Placement);
            }
            Presenter.DrawWorld(args, matrix, TextScale);
            if (Settings.EnhancedDamage)
            {
                for (var groupIndex = 0; groupIndex < _system.Groups.Count; groupIndex++)
                {
                    var group = _system.Groups[groupIndex];
                    if (!group.IsVisible || group.Alpha <= 0)
                        continue;

                    NumberAnchor? anchor = null;
                    if (!group.Source.IsValid() || !_anchors.TryGetValue(group.Source, out anchor))
                    {
                        anchor = null;
                        if (CanDrawGroup(group, args.MapId, viewer, out var position) &&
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
            }

            // Сначала оставляем место новым событиям. У старых групп сохраняем анимированное смещение.
            _numbers.Sort(static (a, b) =>
            {
                var priority = a.Anchor.Priority.CompareTo(b.Anchor.Priority);
                return priority != 0 ? priority : b.Order.CompareTo(a.Order);
            });
            foreach (var item in _numbers)
            {
                DrawGroup(handle, item.Group, item.Anchor.Top, numberScale, args.ViewportBounds, item.Anchor.Bottom);
            }
        }
        finally
        {
            handle.UseShader(null);
            handle.SetTransform(Matrix3x2.Identity);
            _anchors.Clear();
            _numbers.Clear();
            Presenter.Clear();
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

    private int SourcePriority(EntityUid? source, MapCoordinates viewer, MapCoordinates position)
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
                Presenter.Placement.Reserve(bounds);
        }
    }

    private bool IgnoreOccluder(EntityUid entity)
    {
        return entity == _occlusionSource || entity == _player.LocalEntity;
    }

    internal void DrawGroup(DrawingHandleScreen handle,
        SunriseFloatingPopupSystem.PopupGroup group,
        Vector2 anchor,
        float uiScale,
        UIBox2 screen,
        float below = 0)
    {
        if (!group.IsVisible)
            return;

        var scale = uiScale * group.Scale;
        var alpha = group.Alpha;
        var zeroMetrics = NumberFont.GetCharMetrics(new Rune('0'), uiScale);
        var ascent = NumberFont.GetAscent(uiScale);
        var visualCenterOffset = zeroMetrics is { } metrics
            ? (ascent - metrics.BearingY * 0.5f) * group.Scale
            : NumberFont.GetHeight(uiScale) * group.Scale * 0.5f;

        var layout = group.Layout;
        var width = MathF.Round(layout.Width * scale);
        var height = MathF.Round(layout.Height * scale);
        if (!Presenter.Placement.TryPlace(anchor, screen, new Vector2(width, height),
                (AnchorGap + group.Offset) * uiScale, uiScale, out var bounds, below, numeric: true))
            return;
        DrawFrame(handle, bounds, uiScale, alpha);

        var lineHeight = height / layout.Lines.Count;
        var margin = MathF.Max(1, MathF.Round(3 * uiScale));
        for (var i = 0; i < layout.Lines.Count; i++)
        {
            var line = layout.Lines[i];
            var top = bounds.Top + i * lineHeight;
            if (i > 0)
            {
                var y = MathF.Round(top);
                handle.DrawRect(new UIBox2(bounds.Left + margin, y, bounds.Right - margin, y + 1),
                    Separator.WithAlpha(alpha * Settings.Opacity));
            }

            var x = bounds.Left + (width - line.Width * scale) / 2;
            var centerY = top + lineHeight / 2;
            for (var j = line.Start; j < line.Start + line.Count; j++)
            {
                var row = group.Rows[j];
                var textX = x;
                if (Settings.Icons && row.Icon is { } icon)
                {
                    var size = MathF.Round(SunrisePopupLayout.IconSize * scale);
                    var position = new Vector2(MathF.Round(x), MathF.Round(centerY - size / 2));
                    handle.DrawTextureRect(icon,
                        UIBox2.FromDimensions(position, new Vector2(size)),
                        Color.White.WithAlpha(alpha));

                    textX += (SunrisePopupLayout.IconSize + SunrisePopupLayout.IconGap) * scale;
                }

                var textPosition = new Vector2(MathF.Round(textX), MathF.Round(centerY - visualCenterOffset));
                var color = Settings.Icons && Settings.Theme != SunrisePopupTheme.Minimal ? Color.White : row.Style.AccentColor;
                DrawValue(handle, row.Text, textPosition, uiScale, group.Scale, color.WithAlpha(alpha));
                x += (row.ContentWidth + SunrisePopupLayout.ItemGap) * scale;
            }
        }
    }

    private void DrawValue(DrawingHandleScreen handle, string text, Vector2 position, float uiScale, float scale, Color color)
    {
        // Масштаб шрифта — ключ атласа глифов. Анимацию выполняем матрицей, не создавая атлас на каждый кадр.
        handle.SetTransform(Matrix3x2.CreateScale(scale, position));
        try
        {
            handle.DrawString(NumberFont,
                position,
                text,
                uiScale,
                color,
                TextOutline.Default with { Color = Color.Black.WithAlpha(color.A) });
        }
        finally
        {
            handle.SetTransform(Matrix3x2.Identity);
        }
    }
}
