using Content.Shared.Actions;
using Content.Shared.Communications;
using Content.Shared.Ninja.Systems;
using Robust.Shared.GameStates;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.Shared._Sunrise.Antags.Abductor;

[RegisterComponent, NetworkedComponent, Access(typeof(SharedAbductorSystem)), AutoGenerateComponentState]
public sealed partial class AbductorAgentComponent : Component
{
    [DataField("position"), AutoNetworkedField]
    public EntityCoordinates? SpawnPosition;

    [DataField, AutoNetworkedField]
    public EntityUid? Console;

    [DataField, AutoNetworkedField]
    public EntityUid? Scientist;
}

[RegisterComponent, NetworkedComponent, Access(typeof(SharedAbductorSystem)), AutoGenerateComponentState]
public sealed partial class AbductorVestComponent : Component
{
    [DataField, AutoNetworkedField]
    public AbductorArmorModeType CurrentState = AbductorArmorModeType.Stealth;

    [DataField]
    public EntityUid? SelectedAppearance;

    [DataField]
    public EntityUid? AppearanceSource;

    [DataField]
    public EntityUid? SelectAppearanceAction;

    [DataField]
    public EntityUid? AppearanceMenuSource;
}

/// <summary>
/// Использует функцию жилета, соответствующую его текущему режиму.
/// </summary>
public sealed partial class AbductorVestActionEvent : InstantActionEvent;
