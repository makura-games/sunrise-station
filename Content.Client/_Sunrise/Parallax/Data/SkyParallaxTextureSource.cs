using System.Numerics;
using Content.Shared._Sunrise.Parallax;
using JetBrains.Annotations;
using Robust.Client.Graphics;
using Robust.Shared.Prototypes;

#pragma warning disable IDE0130 // Пространство имён совпадает с расширяемой vanilla-подсистемой.
namespace Content.Client.Parallax.Data;

/// <summary>
/// Звёздное небо одним полноэкранным проходом: все плоскости <see cref="ParallaxStarfieldPrototype"/>
/// считаются в координатах неба, поэтому поле бесконечно, не повторяется тайлами и не зависит от размера холста.
/// Поля слоя позволяют сделать небо конкретной карты непохожим на остальные, не копируя набор плоскостей.
/// </summary>
[UsedImplicitly]
[DataDefinition]
public sealed partial class SkyParallaxTextureSource : ProceduralParallaxTextureSource
{
    private static readonly ProtoId<ShaderPrototype> Shader = "SunriseParallaxSky";

    // Хеш ячеек в шейдере периодичен с шагом 4096 ячеек. Сдвиг заворачивается на этот период без шва.
    private const float HashPeriodCells = 4096f;

    /// <summary>
    /// Набор плоскостей звёзд.
    /// </summary>
    [DataField(required: true)]
    public ProtoId<ParallaxStarfieldPrototype> Starfield { get; private set; }

    /// <summary>
    /// Множитель плотности звёзд всех плоскостей.
    /// </summary>
    [DataField]
    public float DensityScale = 1f;

    /// <summary>
    /// Множитель яркости звёзд всех плоскостей.
    /// </summary>
    [DataField]
    public float BrightnessScale = 1f;

    /// <summary>
    /// Переопределение частоты скоплений из прототипа поля.
    /// </summary>
    [DataField]
    public float? ClusterScale;

    /// <summary>
    /// Переопределение контраста скоплений из прототипа поля.
    /// </summary>
    [DataField]
    public float? ClusterContrast;

    /// <summary>
    /// Переопределение палитры ярких звёзд из прототипа поля.
    /// </summary>
    [DataField]
    public List<Color>? Palette;

    /// <summary>
    /// Оттенок, на который умножается цвет точечных звёзд.
    /// </summary>
    [DataField]
    public Color Tint = Color.White;

    // Данные плоскостей, нужные для расчёта сдвига в каждом кадре.
    private readonly float?[] _slowness = new float?[ParallaxStarfieldPrototype.MaxPlanes];
    private readonly Vector2[] _scrolling = new Vector2[ParallaxStarfieldPrototype.MaxPlanes];
    private readonly float[] _period = new float[ParallaxStarfieldPrototype.MaxPlanes];
    private readonly Vector2[] _shifts = new Vector2[ParallaxStarfieldPrototype.MaxPlanes];
    private int _planeCount;

    public SkyParallaxTextureSource()
    {
        Size = new Vector2(1920f, 1080f);
    }

    /// <summary>
    /// Создаёт источник для замены слоя генератора звёзд vanilla.
    /// </summary>
    public static SkyParallaxTextureSource CreateReplacement(ProtoId<ParallaxStarfieldPrototype> starfield)
    {
        return new SkyParallaxTextureSource { Starfield = starfield };
    }

    public override ProtoId<ShaderPrototype>? DefaultShader => Shader;

    /// <summary>
    /// Число плоскостей после загрузки. Пустое небо не рисуется.
    /// </summary>
    public int PlaneCount => _planeCount;

    public override void ApplyParameters(ShaderInstance shader, float seed, IDependencyCollection dependencies)
    {
        base.ApplyParameters(shader, seed, dependencies);

        var prototype = dependencies.Resolve<IPrototypeManager>();
        if (!prototype.TryIndex(Starfield, out var starfield))
        {
            Logger.GetSawmill("parallax").Error($"Unknown parallax starfield prototype {Starfield}");
            _planeCount = 0;
            shader.SetParameter("planeCount", 0f);
            return;
        }

        var max = ParallaxStarfieldPrototype.MaxPlanes;
        var grid = new Vector2[max];
        var radius = new Vector2[max];
        var light = new Vector2[max];
        var twinkle = new Vector2[max];
        var style = new Vector2[max];
        var tint = new Color[max];

        _planeCount = Math.Min(starfield.Planes.Count, max);
        for (var i = 0; i < _planeCount; i++)
        {
            var plane = starfield.Planes[i];
            var cellSize = MathF.Max(plane.CellSize, 0.001f);

            _slowness[i] = plane.Slowness;
            _scrolling[i] = plane.Scrolling;
            _period[i] = HashPeriodCells * cellSize;

            grid[i] = new Vector2(cellSize, Math.Clamp(plane.Density * DensityScale, 0f, 1f));
            radius[i] = Vector2.Max(plane.Radius, new Vector2(0.1f));
            light[i] = new Vector2(plane.Brightness * BrightnessScale, plane.Opacity);
            twinkle[i] = new Vector2(plane.TwinkleSpeed, plane.TwinkleAmount);

            // Второй компонент — показатель распределения, свой у каждого стиля.
            style[i] = plane.Style == StarfieldStyle.Bloom
                ? new Vector2(0f, plane.SizeExponent)
                : new Vector2(1f, plane.BrightnessExponent);
            tint[i] = plane.Color * Tint;
        }

        var sourcePalette = Palette ?? starfield.Palette;
        var palette = new Color[ParallaxStarfieldPrototype.PaletteSize];
        for (var i = 0; i < palette.Length; i++)
        {
            palette[i] = sourcePalette.Count == 0
                ? Color.White
                : sourcePalette[Math.Min(i, sourcePalette.Count - 1)];
        }

        shader.SetParameter("planeCount", (float) _planeCount);
        shader.SetParameter("planeGrid", grid);
        shader.SetParameter("planeRadius", radius);
        shader.SetParameter("planeLight", light);
        shader.SetParameter("planeTwinkle", twinkle);
        shader.SetParameter("planeStyle", style);
        shader.SetParameter("planeTint", tint);
        shader.SetParameter("palette", palette);
        shader.SetParameter("paletteWhiteMix", starfield.PaletteWhiteMix);
        shader.SetParameter("clusterScale", ClusterScale ?? starfield.ClusterScale);
        shader.SetParameter("clusterContrast", ClusterContrast ?? starfield.ClusterContrast);
    }

    /// <summary>
    /// Возвращает максимальную долю движения камеры, на которую смещается одна из плоскостей.
    /// Нужна кешу неба, чтобы понять, когда сдвиг станет заметен.
    /// </summary>
    public float GetMaxParallaxFactor(float layerSlowness, out Vector2 maxScrolling)
    {
        var factor = 0f;
        maxScrolling = Vector2.Zero;
        for (var i = 0; i < _planeCount; i++)
        {
            factor = MathF.Max(factor, MathF.Abs(1f - (_slowness[i] ?? layerSlowness)));
            if (_scrolling[i].LengthSquared() > maxScrolling.LengthSquared())
                maxScrolling = _scrolling[i];
        }

        return factor;
    }

    /// <summary>
    /// Обновляет сдвиг плоскостей для кадра.
    /// </summary>
    /// <param name="shader">Шейдер слоя.</param>
    /// <param name="camera">Положение камеры в метрах относительно дома слоя.</param>
    /// <param name="time">Реальное время в секундах для дрейфа плоскостей.</param>
    /// <param name="layerSlowness">Slowness слоя для плоскостей без своего значения.</param>
    /// <param name="screenSpace">
    /// UI-рендер: смещение плоскости пропорционально slowness, как у тайловых слоёв лобби.
    /// </param>
    /// <param name="pixelsPerMeter">Число экранных пикселей на метр неба.</param>
    public void ApplyPlaneShifts(
        ShaderInstance shader,
        Vector2 camera,
        float time,
        float layerSlowness,
        bool screenSpace,
        float pixelsPerMeter)
    {
        for (var i = 0; i < _planeCount; i++)
        {
            var slowness = _slowness[i] ?? layerSlowness;
            var factor = screenSpace ? slowness : 1f - slowness;
            var shift = camera * factor - _scrolling[i] * time;

            // Заворачиваем на период хеша, чтобы координаты в шейдере оставались малыми и точными.
            var period = _period[i];
            _shifts[i] = new Vector2(
                shift.X - MathF.Floor(shift.X / period) * period,
                shift.Y - MathF.Floor(shift.Y / period) * period);
        }

        shader.SetParameter("planeShift", _shifts);
        shader.SetParameter("pixelsPerMeter", MathF.Max(pixelsPerMeter, 0.001f));
    }
}
