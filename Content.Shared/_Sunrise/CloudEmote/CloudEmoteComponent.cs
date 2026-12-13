namespace Content.Shared._Sunrise.CloudEmote;

/// <summary>
/// Помечает прототип облачка как эмоцию, доступную в команде emote под именем <see cref="Name"/>.
/// </summary>
[RegisterComponent]
public sealed partial class CloudEmoteComponent : Component
{
    [DataField(required: true)]
    public string Name = string.Empty;
}
