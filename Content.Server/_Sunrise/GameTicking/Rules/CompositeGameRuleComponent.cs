using Robust.Shared.Prototypes;

namespace Content.Server._Sunrise.GameTicking.Rules;

/// <summary>
/// Составное игровое правило, запускающее набор дочерних правил при своём старте.
/// </summary>
[RegisterComponent]
public sealed partial class CompositeGameRuleComponent : Component
{
    /// <summary>
    /// Список дочерних правил, запускаемых при старте этого правила.
    /// </summary>
    [DataField(required: true)]
    public List<EntProtoId> Rules = new();

    /// <summary>
    /// Запущенные сущности дочерних правил.
    /// </summary>
    public readonly List<EntityUid> SpawnedRules = new();
}
