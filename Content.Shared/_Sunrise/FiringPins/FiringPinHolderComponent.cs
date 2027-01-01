using Content.Shared.Tools;
using Content.Shared.DoAfter;
using Robust.Shared.Audio;
using Robust.Shared.Containers;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Shared._Sunrise.FiringPins;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class FiringPinHolderComponent : Component
{
    /// <summary>
    /// Whether manual insertion and removal of the pin is disabled.
    /// </summary>
    [DataField]
    public bool PinLocked;

    /// <summary>
    /// How the pin is removed from the gun
    /// </summary>
    [DataField]
    public ProtoId<ToolQualityPrototype> PinExtractionMethod = "Screwing";

    /// <summary>
    /// How long it takes to remove the pin from the gun
    /// </summary>
    [DataField]
    public float PinExtractionDelay = 10f; // DoAfter принимает длительность в секундах.

    /// <summary>
    /// What pins actually fit this gun?
    /// </summary>
    [DataField]
    public IReadOnlyList<string> SupportedPins = [ "Rifle" ];

    [DataField]
    public SoundSpecifier PinExtractionSound = new SoundPathSpecifier("/Audio/Items/pistol_magout.ogg");

    [DataField]
    public SoundSpecifier PinInsertionSound = new SoundPathSpecifier("/Audio/Items/pistol_magin.ogg");

    [ViewVariables]
    public Container PinContainer = default!;

    [AutoNetworkedField]
    public uint PinRevision;

    [ViewVariables]
    public readonly List<DoAfterId> ActivePinRemovals = new();
    public const string PinContainerName = "firing_pin";
}
