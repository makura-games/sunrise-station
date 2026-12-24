using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Shared._Sunrise.CloudEmote;

/// <summary>
/// Персонаж, над которым сейчас показывается облачко эмоции.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class CloudEmoteActiveComponent : Component
{
    [DataField]
    public EntProtoId? EmotePrototype;

    [DataField]
    public CloudEmotePhase Phase = CloudEmotePhase.Start;

    /// <summary>
    /// Сущность текущей фазы облачка; клиент каждый кадр держит её над персонажем.
    /// </summary>
    [DataField, AutoNetworkedField]
    public EntityUid? Emote;
}

public enum CloudEmotePhase : byte
{
    Start,
    Emote,
    End,
}
