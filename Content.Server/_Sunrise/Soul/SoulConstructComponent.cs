using Content.Shared.Whitelist;
using Robust.Shared.Prototypes;

namespace Content.Server._Sunrise.Soul;

/// <summary>Создание тела из оболочки с переносом разума из сосуда или самой оболочки.</summary>
[RegisterComponent]
public sealed partial class SoulConstructComponent : Component
{
    /// <summary>Тело, в которое переносится разум.</summary>
    [DataField(required: true)]
    public EntProtoId BodyPrototype;

    /// <summary>Допустимые сосуды. null допускает любой источник разума, включая оболочку.</summary>
    [DataField]
    public EntityWhitelist? VesselWhitelist;

    /// <summary>Переносит разум, даже если игрок сейчас управляет призраком и может вернуться в тело.</summary>
    [DataField]
    public bool GhostCheckOverride;

    /// <summary>Удаляет оболочку после переноса.</summary>
    [DataField]
    public bool ConsumeShell = true;

    /// <summary>Удаляет сосуд после переноса.</summary>
    [DataField]
    public bool ConsumeVessel = true;
}
