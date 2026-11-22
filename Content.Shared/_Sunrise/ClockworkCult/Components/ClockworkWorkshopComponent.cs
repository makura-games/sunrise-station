using Content.Shared.Materials;
using Content.Shared.Stacks;
using Content.Shared.Whitelist;
using Robust.Shared.Audio;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Shared._Sunrise.ClockworkCult.Components;

/// <summary>
/// Clockwork workshop extension over vanilla <see cref="Content.Shared.Lathe.LatheComponent"/>:
/// handles cultist access restriction, ClockworkPower currency, stack-to-brass conversion, and visual states.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState, AutoGenerateComponentPause]
public sealed partial class ClockworkWorkshopComponent : Component
{
    /// <summary>
    /// Cached available ClockworkPower for client-side <see cref="Content.Shared.Lathe.SharedLatheSystem.CanProduce"/> checks.
    /// </summary>
    [DataField, AutoNetworkedField]
    public int CachedAvailablePower;

    /// <summary>
    /// Whitelist restricting who can open and feed materials into this workshop.
    /// </summary>
    [DataField]
    public EntityWhitelist? Whitelist;

    /// <summary>
    /// Target material produced when converting non-brass stacks in this workshop.
    /// </summary>
    [DataField]
    public ProtoId<MaterialPrototype> ConversionTargetMaterial = "Brass";

    /// <summary>
    /// Stack-to-material conversion ratios (StackTypeId -> required stack count per 1 converted sheet).
    /// </summary>
    [DataField]
    public Dictionary<ProtoId<StackPrototype>, int> ConversionRatios = new();

    /// <summary>
    /// Material units granted per converted sheet.
    /// </summary>
    [DataField]
    public int UnitsPerSheet = 100;

    /// <summary>
    /// Duration of the inserting visual state (<c>workshop_b</c>) after manual stack conversion.
    /// </summary>
    [DataField]
    public TimeSpan InsertingVisualDuration = TimeSpan.FromSeconds(1.5);

    /// <summary>
    /// Timestamp until which the manual conversion inserting visual state remains active.
    /// </summary>
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan? InsertingUntil;

    /// <summary>
    /// Sound played when converting stacks into brass.
    /// </summary>
    [DataField]
    public SoundSpecifier? ConvertSound;

    /// <summary>
    /// Tracks previous producing state to refresh workshop visuals when fabrication finishes.
    /// </summary>
    [ViewVariables]
    public bool WasProducing;
}

[Serializable, NetSerializable]
public enum ClockworkWorkshopLayers : byte
{
    Base,
}

[Serializable, NetSerializable]
public enum ClockworkWorkshopVisuals : byte
{
    State,
}

[Serializable, NetSerializable]
public enum ClockworkWorkshopVisualState : byte
{
    Off,
    Idle,
    Working,
    Inserting,
}

/// <summary>
/// Broadcast event raised whenever the cult's <c>ClockworkPower</c> changes,
/// allowing open workshops to refresh their cached power and UI state immediately.
/// </summary>
[ByRefEvent]
public readonly record struct ClockworkPowerChangedEvent(int AvailablePower);
