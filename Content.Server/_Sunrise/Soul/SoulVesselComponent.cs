using Content.Shared.Whitelist;
using Robust.Shared.Audio;
using Robust.Shared.Localization;
using Robust.Shared.Prototypes;

namespace Content.Server._Sunrise.Soul;

/// <summary>
/// Допуски к поиску игрока и стиранию разума, а также правила извлечения души из сосуда.
/// Поиск игрока и отображение заполненности обеспечивает ToggleableGhostRole.
/// </summary>
[RegisterComponent]
public sealed partial class SoulVesselComponent : Component
{
    [DataField]
    public EntityWhitelist? UserWhitelist;

    [DataField]
    public EntityWhitelist? UserBlacklist;

    [DataField]
    public bool AdminCanManage;

    [DataField]
    public LocId? NotAllowedPopup;

    [DataField]
    public LocId? FullPopup;

    [DataField]
    public LocId? SearchingPopup;

    [DataField]
    public LocId? StartSearchPopup;

    [DataField]
    public EntityWhitelist? ReleaseToolWhitelist;

    [DataField]
    public EntityWhitelist? ReleaseUserWhitelist;

    [DataField]
    public EntityWhitelist? ReleaseUserBlacklist;

    [DataField]
    public TimeSpan ReleaseDelay = TimeSpan.FromSeconds(4);

    [DataField]
    public EntProtoId? ReleasedBodyPrototype;

    [DataField]
    public bool DeleteOnRelease;

    [DataField]
    public bool ReleaseGhostCheckOverride;

    [DataField]
    public SoundSpecifier? ReleaseSound;

    [DataField]
    public LocId? ReleaseEmptyPopup;

    [DataField]
    public LocId? ReleaseStartPopup;

    [DataField]
    public LocId? ReleaseSuccessPopup;

    [DataField]
    public LocId? ReleaseSearchStoppedPopup;
}
