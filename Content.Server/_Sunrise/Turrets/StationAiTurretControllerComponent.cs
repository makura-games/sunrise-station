using Content.Shared._Sunrise.Turrets;
using Robust.Shared.Prototypes;

namespace Content.Server._Sunrise.Turrets;

/// <summary>Позволяет живому ИИ внутри этого ядра применять профиль к турелям своей станции или карты.</summary>
[RegisterComponent]
public sealed partial class StationAiTurretControllerComponent : Component
{
    [DataField(required: true)]
    public ProtoId<TurretControlPrototype> Profile;
}
