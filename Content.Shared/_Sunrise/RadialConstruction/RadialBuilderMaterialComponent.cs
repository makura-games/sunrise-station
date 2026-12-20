using Content.Shared.Whitelist;
using Robust.Shared.GameStates;
using Robust.Shared.Serialization;

namespace Content.Shared._Sunrise.RadialConstruction;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class RadialBuilderMaterialComponent : Component
{
    /// <summary>
    /// Категория рецептов, доступных для материала.
    /// </summary>
    [DataField(required: true), AutoNetworkedField]
    public string Category = string.Empty;

    /// <summary>
    /// Список допуска к строительству из материала.
    /// </summary>
    [DataField, AutoNetworkedField]
    public EntityWhitelist? Whitelist;
}

[NetSerializable, Serializable]
public enum RadialConstructionUiKey : byte
{
    Key
}
