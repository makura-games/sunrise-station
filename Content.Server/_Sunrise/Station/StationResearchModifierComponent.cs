using Content.Server.Research.Systems;

namespace Content.Server._Sunrise.Station;

/// <summary>
/// Меняет скорость, с которой серверы станции сами копят очки.
/// </summary>
[RegisterComponent, Access(typeof(ResearchSystem))]
public sealed partial class StationResearchModifierComponent : Component
{
    /// <summary>
    /// Множитель очков, которые серверы копят сами. Артефакты, диски и награды приносят столько же, сколько всегда.
    /// </summary>
    [DataField(required: true)]
    public float PassivePoints = 1f;
}
