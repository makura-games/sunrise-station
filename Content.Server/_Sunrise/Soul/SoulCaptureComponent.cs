using Content.Shared.Whitelist;
using Content.Shared._Sunrise.Soul;
using Robust.Shared.Localization;
using Robust.Shared.Prototypes;

namespace Content.Server._Sunrise.Soul;

/// <summary>
/// Правила захвата разума в предмет. Хранение разума обеспечивает MindContainer.
/// </summary>
[RegisterComponent]
public sealed partial class SoulCaptureComponent : Component
{
    [DataField(required: true)]
    public EntityWhitelist UserWhitelist = new();

    [DataField]
    public EntityWhitelist? UserBlacklist;

    [DataField]
    public EntityWhitelist? TargetWhitelist;

    [DataField]
    public EntityWhitelist? TargetBlacklist;

    [DataField]
    public EntityWhitelist? BrainWhitelist;

    [DataField]
    public bool AllowCritical;

    [DataField]
    public bool AllowDetachedBrain;

    [DataField]
    public float CaptureBodyTime = 9f;

    [DataField]
    public float CaptureBrainTime = 4f;

    [IncludeDataField]
    public SoulConsumptionSettings Consumption = new();

    [DataField]
    public LocId? NotAllowedPopup;

    [DataField]
    public LocId? FullPopup;

    [DataField]
    public LocId? SearchingPopup;

    [DataField]
    public LocId? TargetAlivePopup;

    [DataField]
    public LocId? NoSoulPopup;

    [DataField]
    public LocId? StartPopup;

    [DataField]
    public LocId? SuccessPopup;
}
