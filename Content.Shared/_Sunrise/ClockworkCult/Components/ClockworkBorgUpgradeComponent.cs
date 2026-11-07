using Robust.Shared.Audio;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Shared._Sunrise.ClockworkCult.Components;

[RegisterComponent, NetworkedComponent]
public sealed partial class ClockworkBorgUpgradeComponent : Component
{
    /// <summary>
    /// Identifier of the borg lawset installed upon upgrade.
    /// </summary>
    [DataField]
    public string LawsetId = "RatvarLawset";

    [DataField]
    public SoundSpecifier UpgradeSound = new SoundPathSpecifier("/Audio/_Sunrise/ClockworkCult/reconstruct.ogg");

    [DataField]
    public float WalkSpeedBonus = 1.0f;

    [DataField]
    public float SprintSpeedBonus = 1.5f;
}
