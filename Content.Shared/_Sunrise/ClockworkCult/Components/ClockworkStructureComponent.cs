using Robust.Shared.GameStates;
using Robust.Shared.Audio;

namespace Content.Shared._Sunrise.ClockworkCult.Components;

[RegisterComponent, NetworkedComponent]
public sealed partial class ClockworkStructureComponent : Component
{
    /// <summary>Звук маскировки и раскрытия структуры плитой; при отсутствии используется звук плиты.</summary>
    [DataField]
    public SoundSpecifier? DisguiseSound;

    /// <summary>Функциональная постройка ускоряет чары в своей и восьми соседних клетках.</summary>
    [DataField]
    public bool AcceleratesEnchanting;
}
