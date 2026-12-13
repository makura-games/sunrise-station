namespace Content.Server._Sunrise.DmArena;

[RegisterComponent]
public sealed partial class DmArenaMindSwapComponent : Component
{
    [ViewVariables]
    public EntityUid OriginalMind;

    [ViewVariables]
    public EntityUid DisposableMind;
}
