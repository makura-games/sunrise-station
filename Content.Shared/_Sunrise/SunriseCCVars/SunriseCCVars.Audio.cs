using Robust.Shared.Configuration;

namespace Content.Shared._Sunrise.SunriseCCVars;

public sealed partial class SunriseCCVars
{
    // Линейные множители. При 100% сохраняется исходная громкость звука.
    public static readonly CVarDef<float> FootstepsVolume =
        CVarDef.Create("audio.footsteps_volume", 1f, CVar.CLIENTONLY | CVar.ARCHIVE);

    public static readonly CVarDef<float> CombatVolume =
        CVarDef.Create("audio.combat_volume", 1f, CVar.CLIENTONLY | CVar.ARCHIVE);

    public static readonly CVarDef<float> VoiceVolume =
        CVarDef.Create("audio.voice_volume", 1f, CVar.CLIENTONLY | CVar.ARCHIVE);

    public static readonly CVarDef<float> AnnouncementsVolume =
        CVarDef.Create("audio.announcements_volume", 1f, CVar.CLIENTONLY | CVar.ARCHIVE);

    public static readonly CVarDef<float> EffectsVolume =
        CVarDef.Create("audio.effects_volume", 1f, CVar.CLIENTONLY | CVar.ARCHIVE);
}
