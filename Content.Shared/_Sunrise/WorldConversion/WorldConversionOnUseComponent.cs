using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Shared._Sunrise.WorldConversion;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class WorldConversionOnUseComponent : Component
{
    [DataField, AutoNetworkedField]
    public ProtoId<WorldConversionMapPrototype> ConversionMap = "ClockworkWorldConversion";

    [DataField, AutoNetworkedField]
    public float Radius = 3.5f;
}
