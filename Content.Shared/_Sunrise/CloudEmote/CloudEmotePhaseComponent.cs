namespace Content.Shared._Sunrise.CloudEmote;

/// <summary>
/// Сущность одной фазы облачка эмоции; по истечении TimedDespawn сервер показывает следующую фазу.
/// </summary>
[RegisterComponent]
public sealed partial class CloudEmotePhaseComponent : Component
{
    [DataField]
    public EntityUid? Player;
}
