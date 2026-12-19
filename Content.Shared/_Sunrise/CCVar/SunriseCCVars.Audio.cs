using Robust.Shared.Configuration;

namespace Content.Shared._Sunrise.CCVar;

/// <summary>
/// Конфигурационные переменные аудиосистемы Sunrise.
/// </summary>
[CVarDefs]
public sealed partial class SunriseCCVars
{
    /// <summary>
    /// Множитель громкости объёмной реверберации помещений на клиенте.
    /// </summary>
    public static readonly CVarDef<float> RoomReverbVolume =
        CVarDef.Create("audio.room_reverb_volume", 1f, CVar.CLIENTONLY | CVar.ARCHIVE);
}
