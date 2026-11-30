using Robust.Shared.Audio;
using Robust.Shared.GameStates;

namespace Content.Shared._Sunrise.ClockworkCult.Components;

[RegisterComponent, NetworkedComponent]
public sealed partial class ClockworkStructureComponent : Component
{
    /// <summary>Звук разбора конструкции.</summary>
    [DataField]
    public SoundSpecifier DeconstructSound = new SoundPathSpecifier("/Audio/Items/deconstruct.ogg");

    /// <summary>
    /// Множитель времени наложения чар рядом со структурой.
    /// </summary>
    [DataField]
    public float CastTimeModifier = 0.5f;

    /// <summary>
    /// Радиус действия ускорения наложения чар.
    /// </summary>
    [DataField]
    public float BonusRadius = 2.0f;

    /// <summary>
    /// Можно ли закреплять и откреплять структуру заводной плитой.
    /// </summary>
    [DataField]
    public bool CanAnchorWithSlab = true;
}
