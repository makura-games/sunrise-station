using Content.Shared.Popups;
using Content.Shared.Whitelist;
using Robust.Shared.Audio;

namespace Content.Shared._Sunrise.CollectiveMind;

/// <summary>
/// Base data definition for side effects triggered when an entity speaks in a collective mind channel.
/// </summary>
[ImplicitDataDefinitionForInheritors]
public abstract partial class CollectiveMindEffect
{
    /// <summary>
    /// Optional whitelist that the speaker must match for this effect to trigger.
    /// </summary>
    [DataField]
    public EntityWhitelist? SpeakerWhitelist;

    /// <summary>
    /// Optional blacklist that prevents this effect from triggering for matching speakers.
    /// </summary>
    [DataField]
    public EntityWhitelist? SpeakerBlacklist;
}

/// <summary>
/// Makes the speaker whisper in local chat when sending a message to a collective mind channel.
/// </summary>
public sealed partial class CollectiveMindWhisperEffect : CollectiveMindEffect
{
    /// <summary>
    /// Optional list of localized phrases to whisper instead of the spoken message.
    /// When empty, the original collective mind message is whispered.
    /// </summary>
    [DataField]
    public List<LocId> Phrases = [];

    /// <summary>
    /// If true, transforms the whispered message using <see cref="Content.Shared.Speech.EntitySystems.RatvarianLanguageSystem"/>.
    /// </summary>
    [DataField]
    public bool UseRatvarianAccent;

    /// <summary>
    /// Whether to suppress duplicate admin chat logs for the side-effect whisper.
    /// </summary>
    [DataField]
    public bool HideLog = true;

    /// <summary>
    /// Whether to bypass speech action blockers (e.g. mute) when whispering.
    /// </summary>
    [DataField]
    public bool IgnoreActionBlocker;
}

/// <summary>
/// Plays a sound at the speaker's position when sending a message to a collective mind channel.
/// </summary>
public sealed partial class CollectiveMindSoundEffect : CollectiveMindEffect
{
    /// <summary>
    /// Sound to play in PVS around the speaker.
    /// </summary>
    [DataField(required: true)]
    public SoundSpecifier Sound = default!;
}

/// <summary>
/// Displays a PVS popup around the speaker when sending a message to a collective mind channel.
/// </summary>
public sealed partial class CollectiveMindPopupEffect : CollectiveMindEffect
{
    /// <summary>
    /// Localized popup message shown to nearby entities.
    /// Supports <c>$entity</c> argument.
    /// </summary>
    [DataField(required: true)]
    public LocId Message = default!;

    /// <summary>
    /// Visual style of the popup.
    /// </summary>
    [DataField]
    public PopupType PopupType = PopupType.Small;

    /// <summary>
    /// If true, only shows the popup when the speaker cannot speak (e.g. muted).
    /// </summary>
    [DataField]
    public bool OnlyWhenMuted;
}
