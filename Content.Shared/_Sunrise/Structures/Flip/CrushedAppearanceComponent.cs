using Robust.Shared.GameStates;

namespace Content.Shared._Sunrise.Structures.Flip;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentPause]
public sealed partial class CrushedAppearanceComponent : Component
{
    [AutoPausedField]
    public TimeSpan EndTime;

}
