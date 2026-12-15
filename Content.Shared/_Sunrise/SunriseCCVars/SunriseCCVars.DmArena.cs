using Robust.Shared.Configuration;

namespace Content.Shared._Sunrise.SunriseCCVars;

public sealed partial class SunriseCCVars
{
    // Настройки ДМ арены

    /// <summary>
    /// Включена ли ДМ арена.
    /// </summary>
    public static readonly CVarDef<bool> DmArenaEnabled =
        CVarDef.Create("dmarena.enabled", true, CVar.SERVERONLY);

    /// <summary>
    /// Через сколько минут раунда загружается карта арены.
    /// </summary>
    public static readonly CVarDef<int> DmArenaOpenDelay =
        CVarDef.Create("dmarena.open_delay", 4, CVar.SERVERONLY);

    /// <summary>
    /// Через сколько минут раунда арена открывается игрокам.
    /// </summary>
    public static readonly CVarDef<int> DmArenaPlayerOpenDelay =
        CVarDef.Create("dmarena.player_open_delay", 5, CVar.SERVERONLY);

    /// <summary>
    /// Пополнять ли боеприпасы за убийство.
    /// </summary>
    public static readonly CVarDef<bool> DmArenaRefill =
        CVarDef.Create("dmarena.refill", true, CVar.SERVERONLY);
}
