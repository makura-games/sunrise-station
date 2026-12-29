using System.Numerics;
using Content.Shared._Sunrise.TimeDilation;
using Robust.Client.Graphics;
using Robust.Client.Timing;
using Robust.Shared.Enums;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.Client._Sunrise.TimeDilation;

/// <summary>Рисует шейдеры полей замедления, передавая им фактический радиус и время поля.</summary>
/// <remarks>
/// Шейдер может использовать <c>fieldRadius</c> в тайлах, <c>radiusSpeed</c> в тайлах в секунду, <c>centerUv</c>, <c>quadScale</c>,
/// <c>tint</c>, <c>opacity</c>, <c>age</c> и <c>remaining</c> в секундах.
/// Для бессрочного поля <c>remaining</c> равен -1.
/// </remarks>
public sealed partial class TimeDilationFieldOverlay : Overlay
{
    [Dependency] private IEntityManager _entities = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private IClientGameTiming _timing = default!;

    private static readonly TimeSpan RadiusSampleInterval = TimeSpan.FromSeconds(1.0 / 60.0);

    private readonly SharedTransformSystem _transform;
    private readonly SharedTimeDilationSystem _fields;
    private readonly Dictionary<ShaderPrototype, ShaderPool> _shaders = new();
    private readonly List<VisibleField> _visibleFields = new();

    private readonly record struct VisibleField(ShaderPrototype Shader, Box2 Bounds, Vector2 CenterUv, Color Tint,
        float Opacity, float Age, float Remaining, float Radius, float RadiusSpeed, float Padding, bool UsesScreenTexture);

    private sealed class ShaderPool
    {
        public readonly List<ShaderInstance> Instances = new();
        public int Used;
    }

    public override OverlaySpace Space => OverlaySpace.WorldSpaceBelowFOV;

    public TimeDilationFieldOverlay()
    {
        IoCManager.InjectDependencies(this);
        _transform = _entities.System<SharedTransformSystem>();
        _fields = _entities.System<SharedTimeDilationSystem>();
        ZIndex = 1;
    }

    protected override bool BeforeDraw(in OverlayDrawArgs args)
    {
        _visibleFields.Clear();
        RequestScreenTexture = false;
        if (args.Viewport.Eye == null || args.MapId == MapId.Nullspace)
            return false;

        var viewportSize = (Vector2) args.Viewport.Size;
        // Привязываем границу к полученному состоянию, сохраняя плавность между тиками.
        var ticksAhead = _timing.LastRealTick.Value == 0 ? 0 : Math.Max(0L, (long) _timing.CurTick.Value - _timing.LastRealTick.Value);
        var snapshotTime = _timing.CurTime - TimeSpan.FromTicks(_timing.TickPeriod.Ticks * ticksAhead);
        var query = _entities.AllEntityQueryEnumerator<TimeDilationFieldComponent, TransformComponent, MetaDataComponent>();
        while (query.MoveNext(out var uid, out var field, out var xform, out var meta))
        {
            if (field.Shader == null || field.ShaderOpacity <= 0f || xform.MapID != args.MapId ||
                (meta.Flags & MetaDataFlags.Detached) != 0)
                continue;

            var fieldTime = _fields.GetFieldTime(uid, meta);
            var now = fieldTime < snapshotTime ? fieldTime : snapshotTime;
            var radius = _fields.GetFieldRadius((uid, field), now);
            if (!float.IsFinite(radius) || radius <= 0f)
                continue;

            // Запас геометрии нужен для внешнего свечения. Кромка остаётся на радиусе игрового поля.
            var center = _transform.GetWorldPosition(xform);
            var padding = float.IsFinite(field.ShaderPadding) ? MathF.Max(1f, field.ShaderPadding) : 1f;
            var bounds = Box2.CenteredAround(center, new Vector2(2f * radius * padding));
            if (!bounds.Intersects(args.WorldAABB) || !_prototypes.TryIndex<ShaderPrototype>(field.Shader, out var shader))
                continue;

            var screen = args.Viewport.WorldToLocal(center) / viewportSize;
            var previousRadius = _fields.GetFieldRadius((uid, field), now - RadiusSampleInterval);
            var radiusSpeed = (radius - previousRadius) / (float) RadiusSampleInterval.TotalSeconds;
            _visibleFields.Add(new VisibleField(
                shader,
                bounds,
                new Vector2(screen.X, 1f - screen.Y),
                field.ShaderColor,
                Math.Clamp(field.ShaderOpacity, 0f, 1f),
                MathF.Max(0f, (float) (now - field.StartTime).TotalSeconds),
                field.EndTime is { } end ? (float) (end - now).TotalSeconds : -1f,
                radius,
                radiusSpeed,
                padding,
                field.ShaderUsesScreenTexture));
            RequestScreenTexture |= field.ShaderUsesScreenTexture;
        }

        return _visibleFields.Count > 0;
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        foreach (var pool in _shaders.Values)
            pool.Used = 0;

        var handle = args.WorldHandle;
        handle.SetTransform(Matrix3x2.Identity);
        try
        {
            foreach (var field in _visibleFields)
            {
                if (field.UsesScreenTexture && ScreenTexture == null)
                    continue;

                if (!_shaders.TryGetValue(field.Shader, out var pool))
                {
                    pool = new ShaderPool();
                    _shaders.Add(field.Shader, pool);
                }

                if (pool.Used == pool.Instances.Count)
                    pool.Instances.Add(field.Shader.InstanceUnique());

                var shader = pool.Instances[pool.Used++];
                if (field.UsesScreenTexture && ScreenTexture is { } screenTexture)
                    shader.SetParameter("SCREEN_TEXTURE", screenTexture);
                shader.SetParameter("centerUv", field.CenterUv);
                shader.SetParameter("quadScale", field.Padding);
                shader.SetParameter("fieldRadius", field.Radius);
                shader.SetParameter("radiusSpeed", field.RadiusSpeed);
                shader.SetParameter("tint", field.Tint);
                shader.SetParameter("opacity", field.Opacity);
                shader.SetParameter("age", field.Age);
                shader.SetParameter("remaining", field.Remaining);
                handle.UseShader(shader);
                handle.DrawRect(field.Bounds, Color.White);
            }
        }
        finally
        {
            handle.UseShader(null);
        }
    }

    protected override void DisposeBehavior()
    {
        foreach (var pool in _shaders.Values)
        {
            foreach (var shader in pool.Instances)
                shader.Dispose();
        }

        _shaders.Clear();
        _visibleFields.Clear();
        ScreenTexture = null;
        base.DisposeBehavior();
    }
}
