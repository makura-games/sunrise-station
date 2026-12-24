using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Server._Sunrise.Planets.Components;

/// <summary>
/// Земля карты, которую нужно поправить. Появляется на карте с биомом вместе с первой дырой или первым тайлом
/// нового корпуса; заранее нужен только затем, чтобы изменить задержку.
/// </summary>
[RegisterComponent, UnsavedComponent, AutoGenerateComponentPause]
public sealed partial class PlanetGroundComponent : Component
{
    /// <summary>
    /// Сколько ждать, прежде чем затянуть дыры. Без задержки сингулярность бесконечно ела бы одни и те же клетки.
    /// </summary>
    [DataField]
    public TimeSpan RestoreDelay = TimeSpan.FromSeconds(30);

    /// <summary>
    /// Когда затянутся дыры, накопленные с прошлого раза.
    /// </summary>
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan NextRestore;

    /// <summary>
    /// Клетки земли без тайла.
    /// </summary>
    [ViewVariables]
    public HashSet<Vector2i> Holes = new();

    /// <summary>
    /// Участки карты, над которыми только что появился корпус.
    /// </summary>
    [ViewVariables]
    public List<Box2> Covered = new();
}
