using Content.Shared.Chemistry.Reagent;

namespace Content.Server._Sunrise.Chemistry;

[RegisterComponent]
public sealed partial class IntoxicationMusicComponent : Component
{
    public ReagentIntoxicationMusic? Pending;
    public ReagentIntoxicationMusic? Active;
}
