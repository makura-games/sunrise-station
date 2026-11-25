using Content.Shared._Sunrise.FactionWorkshop;
using Content.Shared.Stacks;
using Robust.Shared.Audio;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Shared._Sunrise.ClockworkCult.Components;

/// <summary>
/// Active Touch of Midas spell component, allowing the caster to transmute metals, brass, and silicons.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class SunriseTouchSpellMidasComponent : Component
{
    /// <summary>
    /// Stack type treated as regular metal (converted to brass using <see cref="MetalToBrassRatio"/>).
    /// </summary>
    [DataField]
    public ProtoId<StackPrototype> MetalStackType = "Steel";

    /// <summary>
    /// Amount of steel required per 1 produced brass sheet (matches Paradise <c>CLOCK_METAL_TO_BRASS</c>).
    /// </summary>
    [DataField]
    public int MetalToBrassRatio = 5;

    /// <summary>
    /// Stack type treated as plasteel (converted to brass at a 1:1 ratio).
    /// </summary>
    [DataField]
    public ProtoId<StackPrototype> PlasteelStackType = "Plasteel";

    /// <summary>
    /// Stack type treated as brass (opens radial choice between a clockwork slab and an integration cog).
    /// </summary>
    [DataField]
    public ProtoId<StackPrototype> BrassStackType = "Brass";

    /// <summary>
    /// Prototype spawned when transmuting steel or plasteel into brass sheets.
    /// </summary>
    [DataField]
    public EntProtoId SheetBrassPrototype = "SheetBrass1";

    /// <summary>
    /// Prototype spawned when transmuting brass into a clockwork slab.
    /// </summary>
    [DataField]
    public EntProtoId ClockSlabPrototype = "SunriseClockworkSlab";

    /// <summary>
    /// Prototype spawned when transmuting brass into an integration cog.
    /// </summary>
    [DataField]
    public EntProtoId IntegrationCogPrototype = "SunriseIntegrationCog";

    /// <summary>
    /// Faction identifier used when querying or consuming cult power.
    /// </summary>
    [DataField]
    public ProtoId<SunriseFactionPrototype> Faction = "Clockwork";

    /// <summary>
    /// Sound played when Midas Touch successfully transmutes or converts a target.
    /// </summary>
    [DataField]
    public SoundSpecifier? CastSound = new SoundPathSpecifier("/Audio/_Sunrise/ClockworkCult/cult_spell.ogg");

    /// <summary>
    /// Phrase whispered by the caster upon successfully applying Midas Touch (matches <c>clock_magic.dm</c>).
    /// </summary>
    [DataField]
    public LocId CastWhisperPhrase = "clockwork-midas-whisper";

    /// <summary>
    /// Marauder shell prototype spawned when transmuting an empty or dead station AI core.
    /// </summary>
    [DataField]
    public EntProtoId MarauderShellPrototype = "SunriseMarauderShell";

    /// <summary>
    /// Sparks effect prototype spawned when channeling Midas Touch on a silicon.
    /// </summary>
    [DataField]
    public EntProtoId SparksPrototype = "EffectSparks";

    /// <summary>
    /// Sound played when starting Midas Touch channeling on a silicon.
    /// </summary>
    [DataField]
    public SoundSpecifier SiliconStartSound = new SoundPathSpecifier("/Audio/_Sunrise/ClockworkCult/airlockforced.ogg");

    /// <summary>
    /// DoAfter duration when converting a living cyborg or station AI.
    /// </summary>
    [DataField]
    public TimeSpan SiliconConvertDelay = TimeSpan.FromSeconds(9);

    /// <summary>
    /// Stun/paralyze duration applied to a cyborg after Midas Touch conversion.
    /// </summary>
    [DataField]
    public TimeSpan BorgStunDuration = TimeSpan.FromSeconds(6);

    /// <summary>
    /// Brass stack awaiting selection in the radial menu; consumed only after a confirmed choice.
    /// </summary>
    [ViewVariables]
    public EntityUid? PendingBrassTarget;

    /// <summary>
    /// Prepared action entity that spawned this aura; removed when the spell is actually consumed.
    /// </summary>
    [ViewVariables]
    public EntityUid? SourceAction;
}

/// <summary>
/// Raised when Midas Touch is successfully applied so server-side systems can emit the incantation whisper.
/// </summary>
[ByRefEvent]
public readonly record struct ClockworkMidasAppliedEvent(EntityUid User, string Phrase);
