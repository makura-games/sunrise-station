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

    // Состояние гиперпространства: сдвиг плоскостей накапливается по кадрам, пока звёзды растянуты.
    private readonly Vector2[] _warpShifts = new Vector2[ParallaxStarfieldPrototype.MaxPlanes];
    private Vector2 _lastCamera;
    private float _lastTime;
    private bool _warpActive;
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
        var cluster = new float[max];
        var clusterScale = MathF.Max(ClusterScale ?? starfield.ClusterScale, 0.0001f);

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

            // Шум скоплений живёт на решётке из степени двойки ячеек: так он повторяется с тем же периодом,
            // что и хеш звёзд, и небо не меняется при завороте сдвига, например при переходе через ноль координат.
            var clusterCells = 1f / (clusterScale * cellSize);
            cluster[i] = Math.Clamp(MathF.Pow(2f, MathF.Round(MathF.Log2(clusterCells))), 1f, 1024f);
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
        shader.SetParameter("planeCluster", cluster);
        shader.SetParameter("palette", palette);
        shader.SetParameter("paletteWhiteMix", starfield.PaletteWhiteMix);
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
    /// Передаёт шейдеру гравитационные линзы, растяжение звёзд гиперпространства и перекраску звёзд.
    /// </summary>
    /// <param name="shader">Шейдер слоя.</param>
    /// <param name="lensOffsets">Центры линз в метрах относительно глаза, массив из четырёх элементов.</param>
    /// <param name="lensRadii">Радиусы Эйнштейна в метрах, массив из четырёх элементов.</param>
    /// <param name="lensCount">Число используемых линз.</param>
    /// <param name="warp">Растяжение звёзд текущего кадра.</param>
    /// <param name="starTint">Цвет перекраски звёзд, альфа — сила перекраски.</param>
    public void ApplyModifiers(
        ShaderInstance shader,
        Vector2[] lensOffsets,
        float[] lensRadii,
        int lensCount,
        in SkyWarp warp,
        Color starTint)
    {
        shader.SetParameter("lensCenter", lensOffsets);
        shader.SetParameter("lensRadius", lensRadii);
        shader.SetParameter("lensCount", (float) lensCount);
        shader.SetParameter("warpStretch", MathF.Max(warp.Stretch, 1f));
        shader.SetParameter("warpDirection", warp.Direction);
        shader.SetParameter("warpAnchor", warp.Anchor);
        shader.SetParameter("starTint", starTint);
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
    /// <param name="warp">Растяжение звёзд текущего кадра.</param>
    public void ApplyPlaneShifts(
        ShaderInstance shader,
        Vector2 camera,
        float time,
        float layerSlowness,
        bool screenSpace,
        float pixelsPerMeter,
        in SkyWarp warp)
    {
        // Пока звёзды растянуты, небо сжато вдоль оси полёта. Абсолютный сдвиг в сжатом пространстве
        // менялся бы скачками при росте растяжения, поэтому сдвиг накапливается по кадрам.
        var warping = !screenSpace && warp.Stretch > 1.001f;
        var integrate = warping && _warpActive && (camera - _lastCamera).Length() < 64f;
        var cameraDelta = camera - _lastCamera;
        var timeDelta = time - _lastTime;

        for (var i = 0; i < _planeCount; i++)
        {
            var slowness = _slowness[i] ?? layerSlowness;
            var factor = screenSpace ? slowness : 1f - slowness;
            var period = _period[i];

            Vector2 shift;
            if (integrate)
            {
                var delta = cameraDelta * factor - _scrolling[i] * timeDelta;
                var along = Vector2.Dot(delta, warp.Direction);
                delta += warp.Direction * (along / warp.Stretch - along);
                shift = _warpShifts[i] + delta;
            }
            else
            {
                shift = camera * factor - _scrolling[i] * time;
            }

            // Заворачиваем на период хеша, чтобы координаты в шейдере оставались малыми и точными.
            shift = new Vector2(
                shift.X - MathF.Floor(shift.X / period) * period,
                shift.Y - MathF.Floor(shift.Y / period) * period);
            _warpShifts[i] = shift;
            _shifts[i] = shift;
        }

        _warpActive = warping;
        _lastCamera = camera;
        _lastTime = time;

        shader.SetParameter("planeShift", _shifts);
        shader.SetParameter("pixelsPerMeter", MathF.Max(pixelsPerMeter, 0.001f));
    }
}

/// <summary>
/// Растяжение звёзд неба в гиперпространстве.
/// </summary>
/// <param name="Stretch">Во сколько раз звёзды вытянуты вдоль оси, единица — без растяжения.</param>
/// <param name="Direction">Единичный вектор оси полёта в мире.</param>
/// <param name="Anchor">
/// Расстояние в метрах до точки впереди по курсу, от которой звёзды разбегаются при растяжении.
/// </param>
public readonly record struct SkyWarp(float Stretch, Vector2 Direction, float Anchor)
{
    public static readonly SkyWarp None = new(1f, Vector2.UnitY, 0f);
}
