using Robust.Shared.GameStates;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Shared._Sunrise.TimeDilation;

/// <summary>Эффективные множители и серверные вклады источников замедления.</summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(true), AutoGenerateComponentPause]
public sealed partial class TimeDilationComponent : Component
{
    [DataField, AutoNetworkedField]
    public float Movement = 1f;

    [DataField, AutoNetworkedField]
    public float MeleeAttackRate = 1f;

    [DataField, AutoNetworkedField]
    public float ProjectileSpeed = 1f;

    /// <summary>Скорость активных таймеров и отсчёта времени жизни.</summary>
    [AutoNetworkedField]
    public float TimerSpeed = 1f;

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField, AutoNetworkedField]
    public TimeSpan? ExpiresAt;

    internal readonly Dictionary<EntityUid, TimeDilationModifiers> Sources = new();

    [AutoPausedField]
    internal readonly Dictionary<EntityUid, TimeSpan> SourceExpirations = new();
    public bool ClientExpired { get; internal set; }
}
