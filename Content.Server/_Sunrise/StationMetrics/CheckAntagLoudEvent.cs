using Content.Shared.Roles;
using Robust.Shared.Prototypes;

namespace Content.Server._Sunrise.StationMetrics;

/// <summary>
/// Проверяет, раскрылся ли динамический антагонист и должен ли учитываться как громкая угроза.
/// </summary>
[ByRefEvent]
public record struct CheckAntagLoudEvent(
    EntityUid Entity,
    EntityUid MindId,
    ProtoId<AntagPrototype> AntagPrototype,
    bool IsLoud = false);
