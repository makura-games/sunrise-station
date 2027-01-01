using Content.Shared._Sunrise.Photography;
using Robust.Shared.Configuration;

namespace Content.Shared._Sunrise.SunriseCCVars;

public sealed partial class SunriseCCVars
{
    public static readonly CVarDef<int> PhotoIntervalMs = CVarDef.Create("photo.interval_ms", 1000, CVar.SERVER | CVar.REPLICATED);
    public static readonly CVarDef<int> PhotoGallerySize = CVarDef.Create("photo.gallery_size", 50, CVar.SERVERONLY);
    public static readonly CVarDef<int> PhotoCandidates = CVarDef.Create("photo.max_candidates", 1024, CVar.SERVERONLY);
    public static readonly CVarDef<int> PhotoLayers = CVarDef.Create("photo.max_layers", PhotoSnapshot.MaxLayers, CVar.SERVERONLY);
    public static readonly CVarDef<int> PhotoFrameBytes = CVarDef.Create("photo.frame_bytes", PhotoSnapshot.MaxBytes, CVar.SERVERONLY);
    public static readonly CVarDef<int> PhotoRoundBytes = CVarDef.Create("photo.round_bytes", 67108864, CVar.SERVERONLY);
    public static readonly CVarDef<int> PhotoSessionBytes = CVarDef.Create("photo.session_bytes_per_second", 1024 * 1024, CVar.SERVERONLY);
    public static readonly CVarDef<int> PhotoServerBytes = CVarDef.Create("photo.server_bytes_per_second", 4194304, CVar.SERVERONLY);
    public static readonly CVarDef<int> PhotoQueueSize = CVarDef.Create("photo.queue_size", 128, CVar.SERVERONLY);
    public static readonly CVarDef<int> PhotoPerTick = CVarDef.Create("photo.requests_per_tick", 8, CVar.SERVERONLY);
}
