using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.Utility;
using Robust.Shared.ContentPack;
using Robust.Shared.Graphics.RSI;
using Robust.Shared.Utility;
using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;
using static Robust.Client.GameObjects.SpriteComponent;
using Color = Robust.Shared.Maths.Color;

namespace Content.Client._Sunrise.Particles;

// Преобладающий цвет спрайта для оттенка частиц.
public sealed partial class ParticleVisualAnchorSystem
{
    [Dependency] private IResourceManager _resources = default!;

    private const float MinimumDominantAlpha = 0.18f;
    private const float MinimumDominantLuminance = 0.08f;
    private const int DominantColorShift = 4;

    /// <summary>Сколько палитр кадров хранится, прежде чем кэш сбрасывается целиком.</summary>
    private const int MaxCachedPalettes = 512;

    private readonly Dictionary<AtlasTexture, SpritePaletteEntry[]?> _spritePaletteCache = [];
    private readonly Dictionary<int, DominantColorBucket> _dominantColorBuckets = [];

    /// <summary>
    /// Возвращает самый частый видимый цвет текущих кадров спрайта сущности.
    /// </summary>
    public bool TryGetDominantSpriteColor(EntityUid source, out Color color)
    {
        color = default;
        if (TerminatingOrDeleted(source) ||
            !_spriteQuery.TryComp(source, out var sprite) ||
            !sprite.Visible)
        {
            return false;
        }

        _dominantColorBuckets.Clear();

        var screenAngle = (_transform.GetWorldRotation(source) + _eye.CurrentEye.Rotation)
            .Reduced()
            .FlipPositive();

        foreach (var layerObject in sprite.AllLayers)
        {
            if (layerObject is not Layer { Visible: true, Blank: false } layer)
                continue;

            if (layer.CopyToShaderParameters != null || layer.ActualState is not { } state)
                continue;

            var modulation = sprite.Color * layer.Color;
            if (modulation.A <= 0f)
                continue;

            var direction = Layer.GetDirection(state.RsiDirections, screenAngle);
            if (sprite.EnableDirectionOverride)
                direction = sprite.DirectionOverride.Convert(state.RsiDirections);
            direction = direction.OffsetRsiDir(layer.DirOffset);

            var texture = state.GetFrame(direction, layer.AnimationFrame);
            if (!TryGetFramePalette(state, texture, out var palette))
                continue;

            AddPalette(palette, modulation);
        }

        var strongest = default(DominantColorBucket);
        foreach (var bucket in _dominantColorBuckets.Values)
        {
            if (bucket.Weight > strongest.Weight)
                strongest = bucket;
        }

        if (strongest.Weight <= 0f)
            return false;

        color = ParticleColorHelper.EnsureVisible(new Color(
            strongest.Red / strongest.Weight,
            strongest.Green / strongest.Weight,
            strongest.Blue / strongest.Weight,
            1f));
        return true;
    }

    private void AddPalette(SpritePaletteEntry[] palette, Color modulation)
    {
        foreach (var entry in palette)
        {
            var modulated = entry.Color * modulation;
            if (modulated.A < MinimumDominantAlpha)
                continue;

            var luminance = modulated.R * 0.2126f + modulated.G * 0.7152f + modulated.B * 0.0722f;
            if (luminance < MinimumDominantLuminance)
                continue;

            var red = Math.Clamp((int)(modulated.R * byte.MaxValue), 0, byte.MaxValue);
            var green = Math.Clamp((int)(modulated.G * byte.MaxValue), 0, byte.MaxValue);
            var blue = Math.Clamp((int)(modulated.B * byte.MaxValue), 0, byte.MaxValue);
            var bucketKey = (red >> DominantColorShift) << 8 |
                            (green >> DominantColorShift) << 4 |
                            blue >> DominantColorShift;
            var weight = entry.Count * modulated.A;

            _dominantColorBuckets.TryGetValue(bucketKey, out var bucket);
            bucket.Weight += weight;
            bucket.Red += modulated.R * weight;
            bucket.Green += modulated.G * weight;
            bucket.Blue += modulated.B * weight;
            _dominantColorBuckets[bucketKey] = bucket;
        }
    }

    private bool TryGetFramePalette(
        RSI.State state,
        Texture texture,
        out SpritePaletteEntry[] palette)
    {
        palette = [];
        if (texture is not AtlasTexture frame)
            return false;

        if (!_spritePaletteCache.TryGetValue(frame, out var cached))
        {
            if (_spritePaletteCache.Count >= MaxCachedPalettes)
                _spritePaletteCache.Clear();

            LoadStatePalettes(state);
            _spritePaletteCache.TryGetValue(frame, out cached);
        }

        if (cached == null)
            return false;

        palette = cached;
        return true;
    }

    // Движок не отдаёт пиксели текстуры без чтения с видеокарты, поэтому состояние декодируется из исходного файла.
    private void LoadStatePalettes(RSI.State state)
    {
        // Неудача тоже запоминается, чтобы не читать файл повторно.
        foreach (var frame in EnumerateFrames(state))
            _spritePaletteCache[frame] = null;

        try
        {
            DecodeStatePalettes(state);
        }
        catch (Exception e)
        {
            Log.Warning($"Failed to read sprite colors of state '{state.StateId.Name}' in '{state.RSI.Path}': {e.Message}");
        }
    }

    private void DecodeStatePalettes(RSI.State state)
    {
        var frameSize = state.Size;
        var layout = GetSheetLayout(state.RSI);
        var statePath = state.RSI.Path / $"{state.StateId.Name}.png";
        if (_resources.TryContentFileRead(statePath, out var stateStream))
        {
            using (stateStream)
            using (var image = Image.Load<Rgba32>(stateStream))
            {
                var framesPerRow = image.Width / frameSize.X;
                if (framesPerRow <= 0)
                    return;

                // Кадры состояния лежат в листе RSI подряд, начиная с первого.
                var firstIndex = layout.GetIndex(state.Icons[0][0]);
                foreach (var frame in EnumerateFrames(state))
                {
                    var index = layout.GetIndex(frame) - firstIndex;
                    var origin = new Vector2i(index % framesPerRow, index / framesPerRow) * frameSize;
                    _spritePaletteCache[frame] = ExtractPalette(image, origin, frameSize);
                }
            }

            return;
        }

        if (!_resources.TryContentFileRead(state.RSI.Path.WithExtension("rsic"), out var sheetStream))
            return;

        using (sheetStream)
        using (var image = Image.Load<Rgba32>(sheetStream))
        {
            foreach (var frame in EnumerateFrames(state))
                _spritePaletteCache[frame] = ExtractPalette(image, layout.GetPosition(frame), frameSize);
        }
    }

    // Лист RSI может лежать в любом месте общего атласа. Его первый кадр занят всегда, поэтому начало листа — минимум.
    private static RsiSheetLayout GetSheetLayout(RSI rsi)
    {
        var origin = new Vector2i(int.MaxValue, int.MaxValue);
        var right = 0;
        foreach (var state in rsi)
        {
            foreach (var frame in EnumerateFrames(state))
            {
                var position = (Vector2i)frame.SubRegion.TopLeft;
                origin = Vector2i.ComponentMin(origin, position);
                right = Math.Max(right, position.X);
            }
        }

        return new RsiSheetLayout(origin, rsi.Size, (right - origin.X) / rsi.Size.X + 1);
    }

    private static IEnumerable<AtlasTexture> EnumerateFrames(RSI.State state)
    {
        foreach (var directionFrames in state.Icons)
        {
            foreach (var frame in directionFrames)
                yield return frame;
        }
    }

    private static SpritePaletteEntry[]? ExtractPalette(
        Image<Rgba32> image,
        Vector2i origin,
        Vector2i frameSize)
    {
        if (origin.X < 0 ||
            origin.Y < 0 ||
            origin.X + frameSize.X > image.Width ||
            origin.Y + frameSize.Y > image.Height)
        {
            return null;
        }

        var counts = new Dictionary<uint, int>();
        var pixels = image.GetPixelSpan();
        for (var y = 0; y < frameSize.Y; y++)
        {
            for (var x = 0; x < frameSize.X; x++)
            {
                var pixelIndex = (origin.Y + y) * image.Width + origin.X + x;
                var pixel = pixels[pixelIndex];
                if (pixel.A < MinimumDominantAlpha * byte.MaxValue)
                    continue;

                var packed = pixel.R |
                             (uint)pixel.G << 8 |
                             (uint)pixel.B << 16 |
                             (uint)pixel.A << 24;
                counts.TryGetValue(packed, out var count);
                counts[packed] = count + 1;
            }
        }

        if (counts.Count == 0)
            return null;

        var palette = new SpritePaletteEntry[counts.Count];
        var index = 0;
        foreach (var (packed, count) in counts)
        {
            palette[index++] = new SpritePaletteEntry(
                new Color(
                    (byte)packed,
                    (byte)(packed >> 8),
                    (byte)(packed >> 16),
                    (byte)(packed >> 24)),
                count);
        }

        return palette;
    }

    /// <summary>Положение листа RSI внутри текстуры атласа.</summary>
    private readonly record struct RsiSheetLayout(Vector2i Origin, Vector2i FrameSize, int Columns)
    {
        public Vector2i GetPosition(AtlasTexture frame)
        {
            return (Vector2i)frame.SubRegion.TopLeft - Origin;
        }

        public int GetIndex(AtlasTexture frame)
        {
            var position = GetPosition(frame);
            return position.Y / FrameSize.Y * Columns + position.X / FrameSize.X;
        }
    }

    private readonly record struct SpritePaletteEntry(Color Color, int Count);

    private struct DominantColorBucket
    {
        public float Weight;
        public float Red;
        public float Green;
        public float Blue;
    }
}
