using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Shared._Sunrise.ClockworkCult.Components;

/// <summary>
/// Хранит активные эффекты раскрытия культиста: свечение рук при раскрытии энергии и нимб при раскрытии экипажу.
/// Наличие компонента также даёт скидку энергии на чары после раскрытия.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(true)]
public sealed partial class ClockworkRevealedComponent : Component
{
    /// <summary>Прототип визуальных слоёв раскрытия.</summary>
    [DataField, AutoNetworkedField]
    public ProtoId<ClockworkRevealVisualsPrototype> VisualProfile = "SunriseClockworkReveal";

    /// <summary>Множитель цены чар после раскрытия.</summary>
    [DataField, AutoNetworkedField]
    public float EnchantCostMultiplier = 0.75f;

    /// <summary>
    /// Светятся ли руки культиста после раскрытия энергии.
    /// </summary>
    [DataField, AutoNetworkedField]
    public bool PowerRevealed;

    /// <summary>
    /// Активен ли нимб культиста после раскрытия экипажу.
    /// </summary>
    [DataField, AutoNetworkedField]
    public bool CrewRevealed;
}
