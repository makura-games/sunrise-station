using Robust.Shared.Configuration;

namespace Content.Shared._Sunrise.SunriseCCVars;

public sealed partial class SunriseCCVars
{
    /// <summary>
    /// Отражает свет освещённых стен на пол вокруг них. Добавляет несколько проходов GPU за кадр.
    /// </summary>
    public static readonly CVarDef<bool> GlobalIllumination =
        CVarDef.Create("sunrise.gi", true, CVar.CLIENTONLY | CVar.ARCHIVE);

    /// <summary>
    /// Число лучей от каждого пикселя, от 4 до 32. Больше лучей — меньше шума.
    /// </summary>
    public static readonly CVarDef<int> GlobalIlluminationRays =
        CVarDef.Create("sunrise.gi_rays", 8, CVar.CLIENTONLY | CVar.ARCHIVE);

    /// <summary>
    /// Накапливает отражённый свет между кадрами: сильно убирает шум и даёт несколько отскоков вместо одного,
    /// но изменения света доходят за несколько кадров.
    /// </summary>
    public static readonly CVarDef<bool> GlobalIlluminationTemporal =
        CVarDef.Create("sunrise.gi_temporal", true, CVar.CLIENTONLY | CVar.ARCHIVE);

    /// <summary>
    /// Экраны, лампы и другие светящиеся спрайты окрашивают своим цветом всё вокруг.
    /// </summary>
    public static readonly CVarDef<bool> GlobalIlluminationEmission =
        CVarDef.Create("sunrise.gi_emission", true, CVar.CLIENTONLY | CVar.ARCHIVE);

    /// <summary>
    /// Открытый космос слабо светит через окна и даёт полу рядом холодный звёздный оттенок.
    /// </summary>
    public static readonly CVarDef<bool> GlobalIlluminationStarlight =
        CVarDef.Create("sunrise.gi_starlight", true, CVar.CLIENTONLY | CVar.ARCHIVE);

    /// <summary>
    /// Отражённый свет берёт цвет стен и пола, от которых отражается.
    /// </summary>
    public static readonly CVarDef<bool> GlobalIlluminationSurfaceColor =
        CVarDef.Create("sunrise.gi_surface_color", true, CVar.CLIENTONLY | CVar.ARCHIVE);

    /// <summary>
    /// Разрешение отражённого света как доля разрешения карты света, от 0.25 до 1.
    /// </summary>
    public static readonly CVarDef<float> GlobalIlluminationResolution =
        CVarDef.Create("sunrise.gi_resolution", 0.5f, CVar.CLIENTONLY | CVar.ARCHIVE);

    /// <summary>
    /// Отладочный вид: 0 — выключен, 1 — поле расстояний, 2 — только отражённый свет,
    /// 3 — светящиеся пиксели, 4 — цвета поверхностей, 5 — маска тайлов станции.
    /// </summary>
    public static readonly CVarDef<int> GlobalIlluminationDebug =
        CVarDef.Create("sunrise.gi_debug", 0, CVar.CLIENTONLY);

    /// <summary>
    /// Размытие отражённого света против шума лучей, в единицах размытия света движком.
    /// </summary>
    public static readonly CVarDef<float> GlobalIlluminationBlur =
        CVarDef.Create("sunrise.gi_blur", 4f, CVar.CLIENTONLY | CVar.ARCHIVE);

    /// <summary>
    /// Доля света, которую стена отражает на пол.
    /// </summary>
    public static readonly CVarDef<float> GlobalIlluminationStrength =
        CVarDef.Create("sunrise.gi_strength", 0.6f, CVar.SERVER | CVar.REPLICATED);

    /// <summary>
    /// Дальность отражённого света от стены, в тайлах.
    /// </summary>
    public static readonly CVarDef<float> GlobalIlluminationDistance =
        CVarDef.Create("sunrise.gi_distance", 6f, CVar.SERVER | CVar.REPLICATED);

    /// <summary>
    /// Яркость светящихся спрайтов как источников отражённого света относительно света, отражённого стеной.
    /// </summary>
    public static readonly CVarDef<float> GlobalIlluminationEmissionStrength =
        CVarDef.Create("sunrise.gi_emission_strength", 1f, CVar.SERVER | CVar.REPLICATED);

    /// <summary>
    /// Насколько пиксель должен быть ярче падающего на него света, чтобы считаться источником, от 0 до 1.
    /// </summary>
    public static readonly CVarDef<float> GlobalIlluminationEmissionThreshold =
        CVarDef.Create("sunrise.gi_emission_threshold", 0.1f, CVar.SERVER | CVar.REPLICATED);

    /// <summary>
    /// Яркость открытого космоса как источника отражённого света, в той же шкале, что и светящиеся спрайты.
    /// </summary>
    public static readonly CVarDef<float> GlobalIlluminationStarlightStrength =
        CVarDef.Create("sunrise.gi_starlight_strength", 0.3f, CVar.SERVER | CVar.REPLICATED);

    /// <summary>
    /// Насколько цвет стены окрашивает отброшенный ею свет, от 0 до 1. Меняет цвет, но не яркость.
    /// </summary>
    public static readonly CVarDef<float> GlobalIlluminationSurfaceTint =
        CVarDef.Create("sunrise.gi_surface_tint", 0.6f, CVar.SERVER | CVar.REPLICATED);

    /// <summary>
    /// Насколько цветной пол окрашивает свет вокруг, например красный ковёр даёт красноватый отсвет.
    /// Серый пол ничего не меняет, 0 выключает.
    /// </summary>
    public static readonly CVarDef<float> GlobalIlluminationFloorBounce =
        CVarDef.Create("sunrise.gi_floor_bounce", 10f, CVar.SERVER | CVar.REPLICATED);
}
