using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Server._Sunrise.WaveDefense;

/// <summary>
/// На сущность прямо сейчас идут волны мобов.
/// </summary>
[RegisterComponent, UnsavedComponent, AutoGenerateComponentPause, Access(typeof(WaveDefenseSystem))]
public sealed partial class ActiveWaveDefenseComponent : Component
{
    [ViewVariables]
    public ProtoId<WaveDefensePrototype> Defense;

    /// <summary>
    /// Номер последней начатой волны. Ноль, пока идёт подготовка.
    /// </summary>
    [ViewVariables]
    public int Wave;

    /// <summary>
    /// Мобы, которых ещё нужно убить.
    /// </summary>
    [ViewVariables]
    public List<EntityUid> Mobs = new();

    /// <summary>
    /// Мобы, о которых уже предупредили, и места, где они появятся.
    /// </summary>
    [ViewVariables]
    public List<(EntProtoId Mob, EntityCoordinates Spot)> Pending = new();

    /// <summary>
    /// Игроки, которые били мобов волны или чинили цель.
    /// </summary>
    [ViewVariables]
    public HashSet<EntityUid> Defenders = new();

    /// <summary>
    /// Когда система снова займётся этой обороной.
    /// </summary>
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan NextUpdate;

    /// <summary>
    /// Когда появятся мобы, о которых уже предупредили.
    /// </summary>
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan SpawnTime;

    /// <summary>
    /// Когда идущую волну перестанут ждать.
    /// </summary>
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan WaveEnd;
}
