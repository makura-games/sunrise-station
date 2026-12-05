using Robust.Shared.GameStates;
using Robust.Shared.Audio;

namespace Content.Shared._Sunrise.ClockworkCult.Components;

[RegisterComponent, NetworkedComponent]
public sealed partial class ClockworkStructureComponent : Component
{
    /// <summary>Звук маскировки и раскрытия структуры плитой; при отсутствии используется звук плиты.</summary>
    [DataField]
    public SoundSpecifier? DisguiseSound;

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
}
