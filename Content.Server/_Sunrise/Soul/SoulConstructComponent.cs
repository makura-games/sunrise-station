using Content.Shared.Whitelist;
using Robust.Shared.Prototypes;

namespace Content.Server._Sunrise.Soul;

/// <summary>Создание тела из оболочки с переносом разума из сосуда или самой оболочки.</summary>
[RegisterComponent]
public sealed partial class SoulConstructComponent : Component
{
    [DataField(required: true)]
    public EntProtoId BodyPrototype;

    /// <summary>Допустимые сосуды. null допускает любой источник разума, включая оболочку.</summary>
    [DataField]
    public EntityWhitelist? VesselWhitelist;

    [DataField]
    public bool GhostCheckOverride;

    [DataField]
    public bool ConsumeShell = true;

    [DataField]
    public bool ConsumeVessel = true;
}
