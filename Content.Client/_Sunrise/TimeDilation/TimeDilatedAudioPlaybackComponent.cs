using Robust.Shared.Timing;

namespace Content.Client._Sunrise.TimeDilation;

/// <summary>Хранит состояние звукового источника на клиенте.</summary>
[RegisterComponent]
public sealed partial class TimeDilatedAudioPlaybackComponent : Component
{
    internal bool SynchronizePosition = true;
    internal bool PausedByField;
    internal GameTick LastAudioStateTick;
}
