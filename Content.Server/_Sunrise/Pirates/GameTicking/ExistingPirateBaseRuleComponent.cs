using Robust.Shared.Utility;

namespace Content.Server._Sunrise.Pirates.GameTicking;

[RegisterComponent, Access(typeof(ExistingPirateBaseRuleSystem))]
public sealed partial class ExistingPirateBaseRuleComponent : Component
{
    [DataField]
    public ResPath FallbackGridPath = new("/Maps/_Sunrise/Nonstations/pirate_cove.yml");
}
