using Robust.Shared.GameStates;
using Robust.Shared.Map;

namespace Content.Shared._Starlight.Weapons.Cover.Components;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class ProjectileOriginComponent : Component
{
    [DataField, AutoNetworkedField]
    public EntityCoordinates Position;
}
