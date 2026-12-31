using Robust.Shared.Configuration;

namespace Content.Shared._Sunrise.SunriseCCVars;

public sealed partial class SunriseCCVars
{
    /// <summary>
    /// Кеширует отрисованное небо в render target и перерисовывает его только при заметных изменениях.
    /// </summary>
    public static readonly CVarDef<bool> ParallaxSkyCache =
        CVarDef.Create("sunrise.parallax_sky_cache", true, CVar.CLIENTONLY | CVar.ARCHIVE);

    /// <summary>
    /// Частота перерисовки кеша неба ради анимации процедурных слоёв: мерцания, вращения, течения.
    /// </summary>
    public static readonly CVarDef<int> ParallaxSkyCacheFps =
        CVarDef.Create("sunrise.parallax_sky_cache_fps", 30, CVar.CLIENTONLY | CVar.ARCHIVE);

    /// <summary>
    /// Выдаёт картам случайный seed неба на раунд: раскладка звёзд, туманностей и оттенки меняются от раунда к раунду.
    /// </summary>
    public static readonly CVarDef<bool> ParallaxRoundSeed =
        CVarDef.Create("sunrise.parallax_round_seed", true, CVar.SERVERONLY);

    /// <summary>
    /// Разыгрывает случайные небесные события раунда: сверхновую, кометы, пролетающие корабли.
    /// </summary>
    public static readonly CVarDef<bool> ParallaxSkyEvents =
        CVarDef.Create("sunrise.parallax_sky_events", true, CVar.SERVERONLY);
}
