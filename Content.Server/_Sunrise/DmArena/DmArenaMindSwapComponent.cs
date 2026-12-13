namespace Content.Server._Sunrise.DmArena;

/// <summary>
/// Разум игрока отложен, в теле арены играет одноразовый.
/// </summary>
[RegisterComponent]
public sealed partial class DmArenaMindSwapComponent : Component
{
    [ViewVariables]
    public EntityUid OriginalMind;

    [ViewVariables]
    public EntityUid DisposableMind;
}
