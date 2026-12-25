using System.Linq;
using Content.Shared._Sunrise.SunriseCCVars;
using Content.Shared.CCVar;
using Robust.Shared;
using Robust.Shared.Configuration;

namespace Content.Client._Sunrise.Options.UI;

/// <summary>
/// Уровни пресета графики, от самого дешёвого к самому дорогому.
/// </summary>
public enum GraphicsQualityLevel : byte
{
    Low,
    Medium,
    High,
    Ultra,
    Custom,
}

/// <summary>
/// Пресеты качества графики по образцу Starlight: набор CVar и их значение на каждом уровне.
/// </summary>
public static class GraphicsQualityPresets
{
    private static readonly IEntry[] Entries =
    {
        E(CVars.LightResolutionScale, 0.5f, 0.5f, 0.5f, 0.75f),
        E(CVars.LightSoftShadows, false, true, true, true),
        E(CVars.LightBlur, true, true, true, true),

        E(CCVars.AmbientOcclusion, false, true, true, true),
        E(CCVars.AmbientOcclusionResolutionScale, 0.5f, 0.5f, 0.5f, 0.75f),
        E(CCVars.ParallaxLowQuality, true, false, false, false),

        E(SunriseCCVars.GlobalIllumination, false, true, true, true),
        E(SunriseCCVars.GlobalIlluminationRays, 4, 6, 8, 10),
        // Доля от карты света. Относительно экрана у High получаем 0,5 × 0,5 = 25%, у Ultra 0,75 × 0,4 = 30%.
        E(SunriseCCVars.GlobalIlluminationResolution, 0.25f, 0.25f, 0.5f, 0.4f),
        E(SunriseCCVars.GlobalIlluminationEmission, false, false, true, true),
        E(SunriseCCVars.GlobalIlluminationStarlight, false, false, true, true),
        E(SunriseCCVars.GlobalIlluminationSurfaceColor, false, false, true, true),

        E(SunriseCCVars.LightBloomEnabled, false, true, true, true),
        E(SunriseCCVars.ScotopicVision, false, true, true, true),
        E(SunriseCCVars.Vignette, false, true, true, true),
        E(SunriseCCVars.FilmGrain, false, false, true, true),
        E(SunriseCCVars.DustMotes, false, false, true, true),
        E(SunriseCCVars.HeatHaze, false, true, true, true),
        E(SunriseCCVars.FloorGloss, false, false, true, true),
        E(SunriseCCVars.FloorReflections, false, false, false, true),
    };

    internal static IEnumerable<CVarDef> Settings => Entries.Select(entry => entry.Definition);

    private static readonly HashSet<string> CVarNames = Settings.Select(def => def.Name).ToHashSet();

    /// <summary>
    /// Уровень, которому соответствуют значения CVar по умолчанию.
    /// </summary>
    public static readonly GraphicsQualityLevel DefaultLevel = FindLevel(static (entry, level) => entry.MatchesDefault(level));

    /// <summary>
    /// Входит ли CVar с этим именем в пресеты.
    /// </summary>
    public static bool Tracks(string cVarName)
    {
        return CVarNames.Contains(cVarName);
    }

    /// <summary>
    /// Записывает CVar выбранного уровня, кроме перечисленных в <paramref name="except"/>.
    /// </summary>
    public static void Apply(IConfigurationManager cfg, GraphicsQualityLevel level, IReadOnlySet<string>? except = null)
    {
        if (level == GraphicsQualityLevel.Custom)
            return;

        foreach (var entry in Entries)
        {
            if (except?.Contains(entry.Definition.Name) != true)
                entry.Apply(cfg, level);
        }
    }

    /// <summary>
    /// Уровень, которому соответствуют текущие значения CVar, или <see cref="GraphicsQualityLevel.Custom"/>.
    /// </summary>
    public static GraphicsQualityLevel FindLevel(IConfigurationManager cfg)
    {
        return FindLevel((entry, level) => entry.Matches(cfg, level));
    }

    private static GraphicsQualityLevel FindLevel(Func<IEntry, GraphicsQualityLevel, bool> matches)
    {
        for (var level = GraphicsQualityLevel.Low; level < GraphicsQualityLevel.Custom; level++)
        {
            var all = true;
            foreach (var entry in Entries)
            {
                if (matches(entry, level))
                    continue;

                all = false;
                break;
            }

            if (all)
                return level;
        }

        return GraphicsQualityLevel.Custom;
    }

    private static Entry<T> E<T>(CVarDef<T> cVar, T low, T medium, T high, T ultra) where T : notnull
    {
        return new Entry<T>(cVar, low, medium, high, ultra);
    }

    internal static T PreviewValue<T>(CVarDef<T> cvar, GraphicsQualityLevel level, T fallback) where T : notnull
    {
        if (level != GraphicsQualityLevel.Custom)
        {
            foreach (var entry in Entries)
            {
                if (entry is Entry<T> typed && typed.Definition == cvar)
                    return typed.Get(level);
            }
        }

        return fallback;
    }

    private interface IEntry
    {
        CVarDef Definition { get; }
        void Apply(IConfigurationManager cfg, GraphicsQualityLevel level);
        bool Matches(IConfigurationManager cfg, GraphicsQualityLevel level);
        bool MatchesDefault(GraphicsQualityLevel level);
    }

    private sealed class Entry<T>(CVarDef<T> cVar, T low, T medium, T high, T ultra) : IEntry
        where T : notnull
    {
        public CVarDef Definition => cVar;

        public void Apply(IConfigurationManager cfg, GraphicsQualityLevel level)
        {
            cfg.SetCVar(cVar, Get(level));
        }

        public bool Matches(IConfigurationManager cfg, GraphicsQualityLevel level)
        {
            return AreEqual(cfg.GetCVar(cVar), Get(level));
        }

        public bool MatchesDefault(GraphicsQualityLevel level)
        {
            return AreEqual(cVar.DefaultValue, Get(level));
        }

        public T Get(GraphicsQualityLevel level)
        {
            return level switch
            {
                GraphicsQualityLevel.Low => low,
                GraphicsQualityLevel.Medium => medium,
                GraphicsQualityLevel.High => high,
                _ => ultra,
            };
        }

        private static bool AreEqual(T a, T b)
        {
            if (typeof(T) == typeof(float))
                return MathHelper.CloseToPercent((float)(object)a, (float)(object)b);

            return EqualityComparer<T>.Default.Equals(a, b);
        }
    }
}
