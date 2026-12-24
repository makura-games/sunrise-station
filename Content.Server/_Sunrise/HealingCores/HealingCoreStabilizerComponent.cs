using Robust.Shared.Audio;

namespace Content.Server._Sunrise.HealingCores;

/// <summary>
/// Одноразовое средство, которое навсегда останавливает порчу <see cref="HealingCoreComponent"/>.
/// </summary>
[RegisterComponent, Access(typeof(HealingCoreSystem))]
public sealed partial class HealingCoreStabilizerComponent : Component
{
    /// <summary>
    /// Звук применения.
    /// </summary>
    [DataField]
    public SoundSpecifier Sound = new SoundPathSpecifier("/Audio/Items/hypospray.ogg");
}
