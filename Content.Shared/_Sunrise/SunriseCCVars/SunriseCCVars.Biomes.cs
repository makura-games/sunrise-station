using Robust.Shared.Configuration;

namespace Content.Shared._Sunrise.SunriseCCVars;

public sealed partial class SunriseCCVars
{
    /// <summary>
    /// Сколько чанков биома карта с постепенной загрузкой грузит за тик.
    /// Чанки, которые видны игрокам, грузятся сразу и сверх этого числа.
    /// </summary>
    public static readonly CVarDef<int> BiomeStreamLoadChunks =
        CVarDef.Create("biome.stream_load_chunks", 6, CVar.SERVERONLY);

    /// <summary>
    /// Сколько чанков биома карта с постепенной загрузкой выгружает за тик.
    /// </summary>
    public static readonly CVarDef<int> BiomeStreamUnloadChunks =
        CVarDef.Create("biome.stream_unload_chunks", 4, CVar.SERVERONLY);
}
