using Robust.Shared.Configuration;

namespace Content.Shared._Sunrise.SunriseCCVars;

public sealed partial class SunriseCCVars
{
    /// <summary>
    /// Последняя версия сброса графики, применённая в этом клиентском профиле.
    /// </summary>
    public static readonly CVarDef<int> GraphicsSettingsVersion =
        CVarDef.Create("sunrise.graphics_settings_version", 0, CVar.CLIENTONLY | CVar.ARCHIVE);

    /// <summary>
    /// Включает свечение вокруг ламп, экранов и других светящихся объектов.
    /// </summary>
    public static readonly CVarDef<bool> LightBloomEnabled =
        CVarDef.Create("sunrise.light_bloom_enabled", true, CVar.CLIENTONLY | CVar.ARCHIVE);

    /// <summary>
    /// Сила свечения, от 0 до 3. Размытие растягивает свечение тонким слоем, поэтому значения выше 1 полезны.
    /// </summary>
    public static readonly CVarDef<float> LightBloomStrength =
        CVarDef.Create("sunrise.light_bloom_strength", 0.7f, CVar.CLIENTONLY | CVar.ARCHIVE);

    /// <summary>
    /// Качество частиц: 0 — выключены, 1 — низкое, 2 — среднее, 3 — высокое.
    /// Низкое и среднее качество уменьшают число частиц эмиттера до 25% и 50%.
    /// </summary>
    public static readonly CVarDef<int> ParticleQuality =
        CVarDef.Create("particles.quality", 3, CVar.CLIENTONLY | CVar.ARCHIVE);

    /// <summary>
    /// Максимум одновременно живых косметических частиц на всех эмиттерах.
    /// Ниже высокого качества действует меньший предел уровня качества.
    /// </summary>
    public static readonly CVarDef<int> ParticleGlobalBudget =
        CVarDef.Create("particles.global_budget", 8000, CVar.CLIENTONLY | CVar.ARCHIVE);

    /// <summary>
    /// Насколько пиксель должен быть ярче падающего на него света, чтобы светиться, от 0 до 1.
    /// </summary>
    public static readonly CVarDef<float> LightBloomThreshold =
        CVarDef.Create("sunrise.light_bloom_threshold", 0.15f, CVar.CLIENTONLY | CVar.ARCHIVE);

    /// <summary>
    /// Радиус размытия свечения, в тех же единицах, что и размытие света движком.
    /// </summary>
    public static readonly CVarDef<float> LightBloomRadius =
        CVarDef.Create("sunrise.light_bloom_radius", 10f, CVar.CLIENTONLY | CVar.ARCHIVE);

    /// <summary>
    /// Сжимает карту света там, где перекрываются лампы, вместо того чтобы выжигать цвета спрайтов.
    /// </summary>
    public static readonly CVarDef<bool> LightTonemap =
        CVarDef.Create("sunrise.light_tonemap", true, CVar.CLIENTONLY | CVar.ARCHIVE);

    /// <summary>
    /// Множитель карты света перед сжатием.
    /// </summary>
    public static readonly CVarDef<float> LightTonemapExposure =
        CVarDef.Create("sunrise.light_tonemap_exposure", 1f, CVar.SERVER | CVar.REPLICATED);

    /// <summary>
    /// Уровень света, с которого начинается сжатие; должен быть ниже <see cref="LightTonemapMax"/>.
    /// </summary>
    public static readonly CVarDef<float> LightTonemapKnee =
        CVarDef.Create("sunrise.light_tonemap_knee", 0.7f, CVar.SERVER | CVar.REPLICATED);

    /// <summary>
    /// Уровень, к которому стремится сжатый свет, сколько бы ламп ни перекрывалось.
    /// </summary>
    public static readonly CVarDef<float> LightTonemapMax =
        CVarDef.Create("sunrise.light_tonemap_max", 1.15f, CVar.SERVER | CVar.REPLICATED);

    /// <summary>
    /// Клиентское усиление карты света, от 1 до 1.3. Делает пятна света ярче, но не дальше радиуса лампы.
    /// </summary>
    public static readonly CVarDef<float> LightBoost =
        CVarDef.Create("sunrise.light_boost", 1f, CVar.CLIENTONLY | CVar.ARCHIVE);

    /// <summary>
    /// Гамма-яркость всего изображения, от 0.8 до 1.3. Чёрный и белый не меняются.
    /// </summary>
    public static readonly CVarDef<float> ScreenBrightness =
        CVarDef.Create("sunrise.screen_brightness", 1f, CVar.CLIENTONLY | CVar.ARCHIVE);

    /// <summary>
    /// Плохо освещённые места теряют цвет и уходят в синеву, как при сумеречном зрении.
    /// </summary>
    public static readonly CVarDef<bool> ScotopicVision =
        CVarDef.Create("sunrise.scotopic_vision", true, CVar.CLIENTONLY | CVar.ARCHIVE);

    public static readonly CVarDef<float> ScotopicVisionStrength =
        CVarDef.Create("sunrise.scotopic_vision_strength", 0.7f, CVar.CLIENTONLY | CVar.ARCHIVE);

    /// <summary>
    /// Затемнение краёв обзора.
    /// </summary>
    public static readonly CVarDef<bool> Vignette =
        CVarDef.Create("sunrise.vignette", true, CVar.CLIENTONLY | CVar.ARCHIVE);

    public static readonly CVarDef<float> VignetteStrength =
        CVarDef.Create("sunrise.vignette_strength", 0.5f, CVar.CLIENTONLY | CVar.ARCHIVE);

    /// <summary>
    /// Плёночное зерно поверх изображения.
    /// </summary>
    public static readonly CVarDef<bool> FilmGrain =
        CVarDef.Create("sunrise.film_grain", true, CVar.CLIENTONLY | CVar.ARCHIVE);

    public static readonly CVarDef<float> FilmGrainStrength =
        CVarDef.Create("sunrise.film_grain_strength", 0.05f, CVar.CLIENTONLY | CVar.ARCHIVE);

    /// <summary>
    /// Пылинки в ярком свете рядом с лампами.
    /// </summary>
    public static readonly CVarDef<bool> DustMotes =
        CVarDef.Create("sunrise.dust_motes", true, CVar.CLIENTONLY | CVar.ARCHIVE);

    public static readonly CVarDef<float> DustMotesStrength =
        CVarDef.Create("sunrise.dust_motes_strength", 0.6f, CVar.CLIENTONLY | CVar.ARCHIVE);

    /// <summary>
    /// Марево горячего воздуха над огнём и горящими объектами.
    /// </summary>
    public static readonly CVarDef<bool> HeatHaze =
        CVarDef.Create("sunrise.heat_haze", true, CVar.CLIENTONLY | CVar.ARCHIVE);

    public static readonly CVarDef<float> HeatHazeStrength =
        CVarDef.Create("sunrise.heat_haze_strength", 0.7f, CVar.CLIENTONLY | CVar.ARCHIVE);

    /// <summary>
    /// Урон и близкие взрывы на миг расслаивают цвета к краям экрана; взрывы ещё дают вспышку и ударную волну.
    /// </summary>
    public static readonly CVarDef<bool> ImpactEffects =
        CVarDef.Create("sunrise.impact_effects", true, CVar.CLIENTONLY | CVar.ARCHIVE);

    public static readonly CVarDef<float> ImpactEffectsStrength =
        CVarDef.Create("sunrise.impact_effects_strength", 1f, CVar.CLIENTONLY | CVar.ARCHIVE);

    /// <summary>
    /// Цветокоррекция обзора по уровню тревоги станции.
    /// </summary>
    public static readonly CVarDef<bool> ColorGrading =
        CVarDef.Create("sunrise.color_grading", true, CVar.CLIENTONLY | CVar.ARCHIVE);

    public static readonly CVarDef<float> ColorGradingStrength =
        CVarDef.Create("sunrise.color_grading_strength", 1f, CVar.CLIENTONLY | CVar.ARCHIVE);

    /// <summary>
    /// Id прототипа colorGrade для предпросмотра поверх всего; пустая строка выключает предпросмотр.
    /// </summary>
    public static readonly CVarDef<string> ColorGradePreview =
        CVarDef.Create("sunrise.color_grade_preview", string.Empty, CVar.CLIENTONLY);

    /// <summary>
    /// Блики ламп на лужах и полированном полу.
    /// </summary>
    public static readonly CVarDef<bool> FloorGloss =
        CVarDef.Create("sunrise.floor_gloss", true, CVar.CLIENTONLY | CVar.ARCHIVE);

    public static readonly CVarDef<float> FloorGlossStrength =
        CVarDef.Create("sunrise.floor_gloss_strength", 0.6f, CVar.CLIENTONLY | CVar.ARCHIVE);

    /// <summary>
    /// Добавляет отражения видимых спрайтов на полированный пол и лужи при включённых бликах.
    /// </summary>
    public static readonly CVarDef<bool> FloorReflections =
        CVarDef.Create("sunrise.floor_reflections", false, CVar.CLIENTONLY | CVar.ARCHIVE);

    /// <summary>
    /// Растушёвывает край поля зрения, чтобы граница черноты за стенами не была резкой линией.
    /// </summary>
    public static readonly CVarDef<bool> SoftFov =
        CVarDef.Create("sunrise.soft_fov", true, CVar.CLIENTONLY | CVar.ARCHIVE);

    /// <summary>
    /// Ширина растушёвки края поля зрения, от 0 до 1; 1 — четверть тайла.
    /// </summary>
    public static readonly CVarDef<float> SoftFovStrength =
        CVarDef.Create("sunrise.soft_fov_strength", 0.3f, CVar.CLIENTONLY | CVar.ARCHIVE);
}
