using Robust.Shared.Replays;

// ReSharper disable once CheckNamespace
namespace Content.Server.Atmos.EntitySystems;

public sealed partial class GasTileOverlaySystem
{
    [Robust.Shared.IoC.Dependency] private IReplayRecordingManager _replay = default!;
}
