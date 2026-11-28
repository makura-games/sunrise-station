using Content.Shared.Alert;
using Content.Shared.Damage;
using Content.Shared.Tools;
using Robust.Shared.Audio;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Shared._Sunrise.ClockworkCult.Components;

/// <summary>
/// Tracks a cogscarab's wind-up timer, beacon recharge rate, zero-windup damage, alert HUD, and fabricator link.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(raiseAfterAutoHandleState: true, fieldDeltas: true), AutoGenerateComponentPause]
public sealed partial class CogscarabComponent : Component
{
    /// <summary>
    /// Укрытие под мебелью; состояние определяет глубину отрисовки на клиенте.
    /// </summary>
    [DataField, AutoNetworkedField]
    public bool Hidden;

    [DataField]
    public EntProtoId HideActionPrototype = "SunriseActionCogscarabHide";

    [DataField]
    public EntityUid? HideAction;

    /// <summary>
    /// Maximum wind-up duration in seconds (Paradise CLOCK_MAX_WIND_UP_TIMER = 150).
    /// </summary>
    [DataField, AutoNetworkedField]
    public float MaxWindUpSeconds = 150f;

    /// <summary>
    /// Current remaining wind-up duration in seconds.
    /// </summary>
    [DataField, AutoNetworkedField]
    public float WindUpSeconds = 150f;

    /// <summary>
    /// Range in tiles within which an active Herald's Beacon recharges the cogscarab.
    /// </summary>
    [DataField, AutoNetworkedField]
    public float BeaconRange = 5f;

    /// <summary>
    /// Wind-up seconds restored per second when near an active Herald's Beacon.
    /// </summary>
    [DataField, AutoNetworkedField]
    public float BeaconWindUpRate = 10f;

    /// <summary>
    /// Damage dealt per second when wind-up reaches 0.
    /// </summary>
    [DataField, AutoNetworkedField]
    public DamageSpecifier ZeroWindUpDamage = new() { DamageDict = { ["Blunt"] = 2f } };

    /// <summary>
    /// Duration of the manual wind-up DoAfter in seconds.
    /// </summary>
    [DataField, AutoNetworkedField]
    public float WindUpDuration = 3f;

    /// <summary>
    /// Tool quality allowed to wind up the cogscarab in addition to bare hands.
    /// </summary>
    [DataField]
    public ProtoId<ToolQualityPrototype> AnchoringQuality = "Anchoring";

    /// <summary>
    /// Sound played when a cogscarab is wound up.
    /// </summary>
    [DataField]
    public SoundSpecifier? RatchetSound = new SoundPathSpecifier("/Audio/Items/ratchet.ogg");

    /// <summary>
    /// Alert prototype displayed on the cogscarab HUD for its wind-up level.
    /// </summary>
    [DataField]
    public ProtoId<AlertPrototype> WindUpAlertId = "SunriseCogscarabWindUp";

    /// <summary>
    /// Фабрикатор, создавший скарабея; ссылка сохраняется вместе со списком занятых слотов.
    /// </summary>
    [DataField]
    public EntityUid? Fabricator;

    /// <summary>
    /// Whether the low-wind-up warning popup has already been shown below 50%.
    /// </summary>
    public bool LowWindUpWarned;

    /// <summary>
    /// Last displayed alert severity, used to avoid redundant ShowAlert calls.
    /// </summary>
    public short LastAlertSeverity;

    /// <summary>
    /// Next simulation tick timestamp for wind-up decay/recharge.
    /// </summary>
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan NextTick;
}
