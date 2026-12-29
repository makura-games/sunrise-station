using System.Numerics;
using Robust.Client.Graphics;
using Robust.Shared.Enums;
using Robust.Shared.Prototypes;

namespace Content.Client._Sunrise.Particles;

/// <summary>
/// Рисует живые частицы всех эмиттеров.
/// </summary>
public sealed partial class ParticleOverlay : Overlay
{
    [Dependency] private IPrototypeManager _proto = default!;

    private const float MinSpeedForAlignment = 0.001f;

    private readonly ParticleSystem? _system;
    private readonly IReadOnlyList<ActiveEmitter> _emitters;

    private readonly Dictionary<string, ShaderInstance?> _shaderCache = new();

    private readonly List<ActiveEmitter> _sortBuffer = new();
    private static readonly Comparison<ActiveEmitter> RenderLayerComparison = CompareEmitters;

    public override OverlaySpace Space => OverlaySpace.WorldSpaceBelowFOV;

    public ParticleOverlay(ParticleSystem system)
    {
        IoCManager.InjectDependencies(this);
        _system = system;
        _emitters = system.Emitters;
    }

    internal ParticleOverlay(IReadOnlyList<ActiveEmitter> emitters)
    {
        IoCManager.InjectDependencies(this);
        _emitters = emitters;
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        var handle = args.WorldHandle;
        var mapId = args.MapId;
        // Поворот берётся у глаза этого вьюпорта: оверлей рисуется и в дополнительных окнах.
        var eyeAngle = (float)(args.Viewport.Eye?.Rotation ?? Angle.Zero);
        var cosR = MathF.Cos(-eyeAngle);
        var sinR = MathF.Sin(-eyeAngle);
        var particleBounds = args.WorldBounds.Enlarged(ParticleSystem.EmitterCullMargin);
        _system?.AddDrawnView(new ParticleSystem.ParticleView(mapId, particleBounds, eyeAngle));

        _sortBuffer.Clear();
        foreach (var emitter in _emitters)
        {
            if (emitter.Suppressed ||
                emitter.Particles.Count == 0 ||
                emitter.Frames.Length == 0 ||
                emitter.MapCoords.MapId != mapId ||
                !particleBounds.Contains(emitter.MapCoords.Position))
            {
                continue;
            }

            _sortBuffer.Add(emitter);
        }

        if (_sortBuffer.Count == 0)
            return;

        _sortBuffer.Sort(RenderLayerComparison);

        string? activeShader = null;

        foreach (var emitter in _sortBuffer)
        {
            var proto = emitter.Proto;
            var ovr = emitter.Overrides;
            var tex = emitter.Frames[emitter.AnimFrame];
            var baseHalfSize = (ovr?.ParticleSize ?? proto.ParticleSize) * 0.5f;

            var wantedShader = ovr?.Shader ?? (string.IsNullOrEmpty(proto.Shader) ? null : proto.Shader);

            if (wantedShader != activeShader)
            {
                handle.UseShader(wantedShader == null ? null : GetShader(wantedShader));
                activeShader = wantedShader;
            }

            var emitterOrigin = emitter.MapCoords.Position + emitter.SpawnOffset;
            var tintColor = ovr?.ColorOverride ?? emitter.ColorOverride;
            var particleScale = Vector2.Abs(ovr?.ParticleScale ?? proto.ParticleScale);
            var stretchFactor = ovr?.StretchFactor ?? proto.StretchFactor;
            var alignToVelocity = stretchFactor > 0f || proto.AlignToVelocity;

            foreach (var particle in emitter.Particles)
            {
                var t = particle.AgeRatio;

                var color = emitter.Compiled.ColorOverLifetime is { } colorSamples
                    ? CompiledParticleEffect.Sample(colorSamples, t)
                    : Color.InterpolateBetween(ovr?.StartColor ?? proto.StartColor, ovr?.EndColor ?? proto.EndColor, t);

                if (tintColor is { } tint)
                    color *= tint;

                if (emitter.Compiled.AlphaOverLifetime is { } alphaSamples)
                {
                    var alpha = CompiledParticleEffect.Sample(alphaSamples, t);
                    color = color.WithAlpha(color.A * alpha);
                }

                var halfSize = baseHalfSize * particle.SpawnIntensity * particle.SizeMultiplier;
                if (emitter.Compiled.SizeOverLifetime is { } sizeSamples)
                    halfSize *= CompiledParticleEffect.Sample(sizeSamples, t);

                var halfWidth = halfSize * particleScale.X;
                var halfHeight = halfSize * particleScale.Y;

                // Смещение частицы хранится в экранных координатах.
                var local = particle.LocalOffset;
                var worldOffset = new Vector2(local.X * cosR - local.Y * sinR,
                                              local.X * sinR + local.Y * cosR);

                var origin = proto.WorldSpace ? particle.SpawnOrigin : emitterOrigin;
                var worldPos = origin + worldOffset;

                var speedSquared = alignToVelocity ? particle.Velocity.LengthSquared() : 0f;
                float cos;
                float sin;
                if (speedSquared > MinSpeedForAlignment * MinSpeedForAlignment)
                {
                    // Совмещаем ось Y частицы с направлением скорости и учитываем поворот камеры.
                    var speed = MathF.Sqrt(speedSquared);
                    var direction = particle.Velocity * (1f / speed);
                    cos = cosR * direction.Y + sinR * direction.X;
                    sin = sinR * direction.Y - cosR * direction.X;

                    if (stretchFactor > 0f)
                        halfHeight *= 1f + speed * stretchFactor;
                }
                else
                {
                    // Нулевой поворот частицы направлен вверх по экрану.
                    var totalRotation = -eyeAngle + particle.Rotation;
                    cos = MathF.Cos(totalRotation);
                    sin = MathF.Sin(totalRotation);
                }

                handle.SetTransform(new Matrix3x2(cos, sin, -sin, cos, worldPos.X, worldPos.Y));
                handle.DrawTextureRect(tex, new Box2(-halfWidth, -halfHeight, halfWidth, halfHeight), color);
            }
        }

        handle.SetTransform(Matrix3x2.Identity);
        handle.UseShader(null);
    }

    /// <summary>
    /// Сбрасывает кэш шейдеров после перезагрузки прототипов.
    /// </summary>
    public void ClearShaderCache()
    {
        _shaderCache.Clear();
    }

    private ShaderInstance? GetShader(string id)
    {
        if (_shaderCache.TryGetValue(id, out var cached))
            return cached;

        cached = _proto.TryIndex<ShaderPrototype>(id, out var shaderProto)
            ? shaderProto.Instance()
            : null;
        _shaderCache[id] = cached;
        return cached;
    }

    // Порядок: слой отрисовки, затем шейдер и прототип, чтобы реже переключать состояние.
    private static int CompareEmitters(ActiveEmitter left, ActiveEmitter right)
    {
        var layerComparison = (left.Overrides?.RenderLayer ?? left.Proto.RenderLayer)
            .CompareTo(right.Overrides?.RenderLayer ?? right.Proto.RenderLayer);
        if (layerComparison != 0)
            return layerComparison;

        var leftShader = left.Overrides?.Shader ?? left.Proto.Shader;
        var rightShader = right.Overrides?.Shader ?? right.Proto.Shader;
        var shaderComparison = string.CompareOrdinal(leftShader, rightShader);
        return shaderComparison != 0
            ? shaderComparison
            : string.CompareOrdinal(left.Proto.ID, right.Proto.ID);
    }
}
