using Robust.Shared.GameStates;
using Robust.Shared.Utility;

namespace Content.Shared._Sunrise.ClockworkCult.Components;

/// <summary>Прототипные настройки золотых глаз шасси.</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class ClockworkBorgEyesComponent : Component
{
    [DataField(required: true)]
    public ResPath RsiPath;
}
