using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared._Sunrise.Turrets;

/// <summary>Действующее переопределение турели и настройки до первого захвата.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class TurretControlComponent : Component
{
    [DataField(required: true), AutoNetworkedField]
    public ProtoId<TurretControlPrototype> Profile;

    /// <summary>Ядро, чей профиль сейчас действует. Серверное состояние.</summary>
    public EntityUid Controller;

    public bool PreviousEnabled;
    public int PreviousFireMode;
}

[Serializable, NetSerializable]
public enum TurretControlVisuals : byte
{
    Style
}
