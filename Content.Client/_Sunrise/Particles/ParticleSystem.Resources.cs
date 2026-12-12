using System.Numerics;
using Content.Shared._Sunrise.Particles.Prototypes;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Shared.Graphics.RSI;
using Robust.Shared.Serialization.TypeSerializers.Implementations;
using Robust.Shared.Utility;

namespace Content.Client._Sunrise.Particles;

// Текстуры эффектов, формы эмиссии и шум.
public sealed partial class ParticleSystem
{
    private void ResolveFrames(ActiveEmitter emitter)
    {
        var protoId = emitter.Proto.ID;

        if (_frameCache.TryGetValue(protoId, out var cached))
        {
            emitter.Frames = cached.Frames;
            emitter.Delays = cached.Delays;
            return;
        }

        // Ошибка уже записана в лог при первой попытке.
        if (_frameResolveFailures.Contains(protoId))
            return;

        if (!TryLoadFrames(emitter.Proto, out var frames, out var delays))
        {
            _frameResolveFailures.Add(protoId);
            return;
        }

        _frameCache[protoId] = (frames, delays);
        emitter.Frames = frames;
        emitter.Delays = delays;
    }

    private bool TryLoadFrames(ParticleEffectPrototype proto, out Texture[] frames, out float[] delays)
    {
        frames = Array.Empty<Texture>();
        delays = Array.Empty<float>();

        switch (proto.Sprite)
        {
            case SpriteSpecifier.Rsi rsi:
            {
                var path = rsi.RsiPath.IsRooted
                    ? rsi.RsiPath
                    : SpriteSpecifierSerializer.TextureRoot / rsi.RsiPath;

                if (!_resourceCache.TryGetResource<RSIResource>(path, out var resource) ||
                    !resource.RSI.TryGetState(rsi.RsiState, out var state))
                {
                    Log.Error($"Particle effect '{proto.ID}' uses missing RSI state '{rsi.RsiState}' in '{path}'.");
                    return false;
                }

                frames = state.GetFrames(RsiDirection.South);
                delays = state.GetDelays();
                return frames.Length > 0;
            }
            case SpriteSpecifier.Texture texture:
            {
                var path = SpriteSpecifierSerializer.TextureRoot / texture.TexturePath;
                if (!_resourceCache.TryGetResource<TextureResource>(path, out _))
                {
                    Log.Error($"Particle effect '{proto.ID}' uses missing texture '{path}'.");
                    return false;
                }

                frames = [_spriteSystem.Frame0(texture)];
                return true;
            }
            default:
                Log.Error($"Particle effect '{proto.ID}' uses unsupported sprite specifier {proto.Sprite.GetType().Name}.");
                return false;
        }
    }

    private Vector2 SampleEmissionShape(
        ParticleEmissionShapeType shape,
        float radius,
        Vector2 boxExtents,
        Vector2 lineStart,
        Vector2 lineEnd,
        float triangleLength,
        float triangleHalfWidth,
        float emitAngle)
    {
        switch (shape)
        {
            case ParticleEmissionShapeType.CircleEdge:
            {
                var a = _random.NextFloat(0f, MathF.PI * 2f);
                return new Vector2(MathF.Cos(a), MathF.Sin(a)) * radius;
            }
            case ParticleEmissionShapeType.CircleFill:
            {
                var a = _random.NextFloat(0f, MathF.PI * 2f);
                var r = radius * MathF.Sqrt(_random.NextFloat(0f, 1f));
                return new Vector2(MathF.Cos(a), MathF.Sin(a)) * r;
            }
            case ParticleEmissionShapeType.Box:
            {
                return new Vector2(
                    _random.NextFloat(-boxExtents.X, boxExtents.X),
                    _random.NextFloat(-boxExtents.Y, boxExtents.Y));
            }
            case ParticleEmissionShapeType.Line:
            {
                var offset = Vector2.Lerp(lineStart, lineEnd, _random.NextFloat(0f, 1f));
                return RotateEmissionOffset(offset, emitAngle);
            }
            case ParticleEmissionShapeType.Triangle:
            {
                var distanceRatio = MathF.Sqrt(_random.NextFloat(0f, 1f));
                var baseOffset = _random.NextFloat(-MathF.Abs(triangleHalfWidth), MathF.Abs(triangleHalfWidth));
                var offset = new Vector2(
                    baseOffset * distanceRatio,
                    MathF.Max(0f, triangleLength) * distanceRatio);
                return RotateEmissionOffset(offset, emitAngle);
            }
            default:
                return Vector2.Zero;
        }
    }

    private static Vector2 RotateEmissionOffset(Vector2 offset, float emitAngle)
    {
        var cos = MathF.Cos(emitAngle);
        var sin = MathF.Sin(emitAngle);
        return new Vector2(
            offset.X * cos + offset.Y * sin,
            -offset.X * sin + offset.Y * cos);
    }

    // Простой value noise: сетка случайных значений со сглаженной интерполяцией.
    private static float ValueNoise(float x, float y)
    {
        var ix = (int) MathF.Floor(x);
        var iy = (int) MathF.Floor(y);
        var fx = x - ix;
        var fy = y - iy;

        fx = fx * fx * (3f - 2f * fx);
        fy = fy * fy * (3f - 2f * fy);

        var a = Hash(ix, iy);
        var b = Hash(ix + 1, iy);
        var c = Hash(ix, iy + 1);
        var d = Hash(ix + 1, iy + 1);

        return a + (b - a) * fx + (c - a) * fy + (d - b - c + a) * fx * fy;
    }

    private static float Hash(int x, int y)
    {
        var n = x + y * 57;
        n = (n << 13) ^ n;
        return 1f - ((n * (n * n * 15731 + 789221) + 1376312589) & 0x7fffffff) / 1073741824f;
    }
}
