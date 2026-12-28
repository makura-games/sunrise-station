using Robust.Shared.Configuration;

namespace Content.Shared._Sunrise.SunriseCCVars;

public sealed partial class SunriseCCVars
{
    /// <summary>Новые плашки уведомлений над объектами и у курсора.</summary>
    public static readonly CVarDef<bool> EnhancedPopups =
        CVarDef.Create("popups.enhanced", true, CVar.CLIENT | CVar.REPLICATED | CVar.ARCHIVE);

    /// <summary>Новые плашки урона и лечения с разбивкой по типам и суммированием.</summary>
    public static readonly CVarDef<bool> EnhancedDamagePopups =
        CVarDef.Create("popups.enhanced_damage", true, CVar.CLIENT | CVar.REPLICATED | CVar.ARCHIVE);

    /// <summary>Отображать эмоции и действия над головой в плашках вместо речевых пузырей.</summary>
    public static readonly CVarDef<bool> EnhancedEmotePopups =
        CVarDef.Create("popups.enhanced_emotes", true, CVar.CLIENTONLY | CVar.ARCHIVE);

    public static readonly CVarDef<string> DamageTheme =
        CVarDef.Create("damage_popups.theme", "pixel", CVar.CLIENTONLY | CVar.ARCHIVE);

    public static readonly CVarDef<float> DamageDuration =
        CVarDef.Create("damage_popups.duration", 1f, CVar.CLIENTONLY | CVar.ARCHIVE);

    public static readonly CVarDef<bool> DamageAnimations =
        CVarDef.Create("damage_popups.animations", true, CVar.CLIENTONLY | CVar.ARCHIVE);

    public static readonly CVarDef<bool> DamageAvoidOverlap =
        CVarDef.Create("damage_popups.avoid_overlap", true, CVar.CLIENTONLY | CVar.ARCHIVE);

    public static readonly CVarDef<float> PopupTextOpacity =
        CVarDef.Create("popups.background_opacity", 0.85f, CVar.CLIENTONLY | CVar.ARCHIVE);

    public static readonly CVarDef<bool> PopupStylesSeparated =
        CVarDef.Create("popups.styles_separated", false, CVar.CLIENTONLY | CVar.ARCHIVE);

    /// <summary>Стиль фона и рамки.</summary>
    public static readonly CVarDef<string> PopupTheme =
        CVarDef.Create("popups.theme", "pixel", CVar.CLIENTONLY | CVar.ARCHIVE);

    /// <summary>Масштаб текстовых сообщений.</summary>
    public static readonly CVarDef<float> PopupScale =
        CVarDef.Create("popups.scale", 1f, CVar.CLIENTONLY | CVar.ARCHIVE);

    /// <summary>Масштаб чисел и значков.</summary>
    public static readonly CVarDef<float> PopupNumberScale =
        CVarDef.Create("popups.number_scale", 1f, CVar.CLIENTONLY | CVar.ARCHIVE);

    /// <summary>Множитель времени показа.</summary>
    public static readonly CVarDef<float> PopupDuration =
        CVarDef.Create("popups.duration", 1f, CVar.CLIENTONLY | CVar.ARCHIVE);

    /// <summary>Значки типов урона и лечения.</summary>
    public static readonly CVarDef<bool> PopupIcons =
        CVarDef.Create("popups.icons", true, CVar.CLIENTONLY | CVar.ARCHIVE);

    /// <summary>Анимация появления и смещения.</summary>
    public static readonly CVarDef<bool> PopupAnimations =
        CVarDef.Create("popups.animations", true, CVar.CLIENTONLY | CVar.ARCHIVE);

    /// <summary>Раздвигать сообщения соседних целей.</summary>
    public static readonly CVarDef<bool> PopupAvoidOverlap =
        CVarDef.Create("popups.avoid_overlap", true, CVar.CLIENTONLY | CVar.ARCHIVE);

    /// <summary>Показывать дробную часть чисел.</summary>
    public static readonly CVarDef<bool> PopupFractions =
        CVarDef.Create("popups.fractions", false, CVar.CLIENT | CVar.REPLICATED | CVar.ARCHIVE);

    /// <summary>Отображать полученное лечение.</summary>
    public static readonly CVarDef<bool> PopupHealing =
        CVarDef.Create("popups.healing", true, CVar.CLIENT | CVar.REPLICATED | CVar.ARCHIVE);

    /// <summary>
    /// Непрозрачность фона игровых попапов от 0 до 1. Не влияет на рамку, значки и текст.
    /// </summary>
    public static readonly CVarDef<float> DamagePopupsBackgroundOpacity =
        CVarDef.Create("damage_popups.background_opacity", 0.85f, CVar.CLIENTONLY | CVar.ARCHIVE);
}
