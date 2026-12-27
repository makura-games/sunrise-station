using Robust.Shared.Configuration;

namespace Content.Shared._Sunrise.SunriseCCVars;

public sealed partial class SunriseCCVars
{
    /// <summary>
    /// Enables the bloom effect rendered around compatible light fixtures.
    /// </summary>
    public static readonly CVarDef<bool> LightBloomEnabled =
        CVarDef.Create("sunrise.light_bloom_enabled", true, CVar.CLIENTONLY | CVar.ARCHIVE);

    /// <summary>
    /// Controls the bloom effect intensity. A value of zero disables the effect.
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
}
