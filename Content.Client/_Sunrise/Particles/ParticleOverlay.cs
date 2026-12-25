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

    private readonly IReadOnlyList<ActiveEmitter> _emitters;

    private readonly Dictionary<string, ShaderInstance?> _shaderCache = new();

    private readonly List<ActiveEmitter> _sortBuffer = new();
    private static readonly Comparison<ActiveEmitter> RenderLayerComparison = CompareEmitters;

    public override OverlaySpace Space => OverlaySpace.WorldSpaceBelowFOV;

    public ParticleOverlay(ParticleSystem system) : this(system.Emitters)
    {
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
        var eyeAngle = (float) (args.Viewport.Eye?.Rotation ?? Angle.Zero);
        var cosR = MathF.Cos(-eyeAngle);
        var sinR = MathF.Sin(-eyeAngle);
        var particleBounds = args.WorldBounds.Enlarged(ParticleSystem.EmitterCullMargin);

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

            var screenOrigin = emitter.MapCoords.Position;
            var spawnOffset = ParticleSystem.GetEmitterSpawnOffset(emitter);

            foreach (var particle in emitter.Particles)
            {
                var t = particle.AgeRatio;

                var color = emitter.Compiled.ColorOverLifetime is { } colorSamples
                    ? CompiledParticleEffect.Sample(colorSamples, t)
                    : Color.InterpolateBetween(ovr?.StartColor ?? proto.StartColor, ovr?.EndColor ?? proto.EndColor, t);

                var tintColor = ovr?.ColorOverride ?? emitter.ColorOverride;
                if (tintColor is { } tint)
                    color = new Color(color.R * tint.R, color.G * tint.G, color.B * tint.B, color.A * tint.A);

                if (emitter.Compiled.AlphaOverLifetime is { } alphaSamples)
                {
                    var alpha = CompiledParticleEffect.Sample(alphaSamples, t);
                    color = color.WithAlpha(color.A * alpha);
                }

                var halfSize = baseHalfSize * particle.SpawnIntensity * particle.SizeMultiplier;
                if (emitter.Compiled.SizeOverLifetime is { } sizeSamples)
                    halfSize *= CompiledParticleEffect.Sample(sizeSamples, t);
                var particleScale = Vector2.Abs(ovr?.ParticleScale ?? proto.ParticleScale);
                var halfWidth = halfSize * particleScale.X;
                var halfHeight = halfSize * particleScale.Y;

                // Смещение частицы хранится в экранных координатах.
                var local = particle.LocalOffset;
                var worldOffset = new Vector2(local.X * cosR - local.Y * sinR,
                                              local.X * sinR + local.Y * cosR);

                var origin = proto.WorldSpace ? particle.SpawnOrigin : screenOrigin + spawnOffset;
                var worldPos = origin + worldOffset;

                // Вытягивание вдоль скорости; поворот берётся из единичного вектора скорости.
                var stretchFactor = ovr?.StretchFactor ?? proto.StretchFactor;
                if (stretchFactor > 0f)
                {
                    var velLenSq = particle.Velocity.LengthSquared();
                    if (velLenSq > 0.001f * 0.001f)
                    {
                        var velLen = MathF.Sqrt(velLenSq);
                        var stretchY = 1f + velLen * stretchFactor;
                        var invLen = 1f / velLen;
                        var ux = particle.Velocity.X * invLen;
                        var uy = particle.Velocity.Y * invLen;
                        var cV = cosR * uy - sinR * ux;
                        var sV = sinR * uy + cosR * ux;
                        handle.SetTransform(new Matrix3x2(cV, sV, -sV, cV, worldPos.X, worldPos.Y));
                        handle.DrawTextureRect(tex,
                            new Box2(-halfWidth, -halfHeight * stretchY, halfWidth, halfHeight * stretchY),
                            color);
                        continue;
                    }
                }

                if (proto.AlignToVelocity)
                {
                    var velLenSq = particle.Velocity.LengthSquared();
                    if (velLenSq > 0.001f * 0.001f)
                    {
                        var invLen = 1f / MathF.Sqrt(velLenSq);
                        var ux = particle.Velocity.X * invLen;
                        var uy = particle.Velocity.Y * invLen;
                        var cos = cosR * uy - sinR * ux;
                        var sin = sinR * uy + cosR * ux;
                        handle.SetTransform(new Matrix3x2(cos, sin, -sin, cos, worldPos.X, worldPos.Y));
                        handle.DrawTextureRect(tex, new Box2(-halfWidth, -halfHeight, halfWidth, halfHeight), color);
                        continue;
                    }
                }

                // Нулевой поворот частицы направлен вверх по экрану.
                var totalRotation = -eyeAngle + particle.Rotation;
                var cosP = MathF.Cos(totalRotation);
                var sinP = MathF.Sin(totalRotation);
                handle.SetTransform(new Matrix3x2(cosP, sinP, -sinP, cosP, worldPos.X, worldPos.Y));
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
        => _shaderCache.Clear();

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
