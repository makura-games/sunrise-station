using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Server._Sunrise.OreVents;

/// <summary>
/// Машина, которая вскрывает рудную жилу: прилетающий дрон или буровая, которую ставят на жилу сами.
/// </summary>
[RegisterComponent, AutoGenerateComponentPause, Access(typeof(OreVentSystem))]
public sealed partial class OreVentRigComponent : Component
{
    /// <summary>
    /// Сколько машина протянет без питания, прежде чем бурение сорвётся.
    /// </summary>
    [DataField]
    public TimeSpan PowerGrace = TimeSpan.FromSeconds(20);

    /// <summary>
    /// Эффект, с которым машина берётся за работу.
    /// </summary>
    [DataField]
    public EntProtoId? StartEffect;

    /// <summary>
    /// Эффект, с которым машина улетает, чем бы ни кончилось бурение. Без него она остаётся стоять после неудачи.
    /// </summary>
    [DataField]
    public EntProtoId? DepartEffect;

    /// <summary>
    /// Жила, которую машина вскрывает прямо сейчас.
    /// </summary>
    [ViewVariables]
    public EntityUid? Vent;

    /// <summary>
    /// Когда бурение сорвётся, если не вернуть питание.
    /// </summary>
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan? PowerDeadline;
}
