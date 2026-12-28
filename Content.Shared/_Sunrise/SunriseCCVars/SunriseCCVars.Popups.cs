using Robust.Shared.Configuration;

namespace Content.Shared._Sunrise.SunriseCCVars;

public sealed partial class SunriseCCVars
{
    /// <summary>Новые плашки уведомлений над объектами и у курсора.</summary>
    public static readonly CVarDef<bool> EnhancedPopups =
        CVarDef.Create("popups.enhanced", true, CVar.CLIENT | CVar.REPLICATED | CVar.ARCHIVE);

    /// <summary>Отображать эмоции и действия над головой в плашках вместо речевых пузырей.</summary>
    public static readonly CVarDef<bool> EnhancedEmotePopups =
        CVarDef.Create("popups.enhanced_emotes", true, CVar.CLIENTONLY | CVar.ARCHIVE);

    public static readonly CVarDef<float> PopupTextOpacity =
        CVarDef.Create("popups.background_opacity", 0.85f, CVar.CLIENTONLY | CVar.ARCHIVE);

    /// <summary>Стиль фона и рамки.</summary>
    public static readonly CVarDef<string> PopupTheme =
        CVarDef.Create("popups.theme", "pixel", CVar.CLIENTONLY | CVar.ARCHIVE);

    /// <summary>Масштаб текстовых сообщений.</summary>
    public static readonly CVarDef<float> PopupScale =
        CVarDef.Create("popups.scale", 1f, CVar.CLIENTONLY | CVar.ARCHIVE);

    /// <summary>Множитель времени показа.</summary>
    public static readonly CVarDef<float> PopupDuration =
        CVarDef.Create("popups.duration", 1f, CVar.CLIENTONLY | CVar.ARCHIVE);

    /// <summary>Анимация появления и смещения.</summary>
    public static readonly CVarDef<bool> PopupAnimations =
        CVarDef.Create("popups.animations", true, CVar.CLIENTONLY | CVar.ARCHIVE);

    /// <summary>Раздвигать сообщения соседних целей.</summary>
    public static readonly CVarDef<bool> PopupAvoidOverlap =
        CVarDef.Create("popups.avoid_overlap", true, CVar.CLIENTONLY | CVar.ARCHIVE);
}
