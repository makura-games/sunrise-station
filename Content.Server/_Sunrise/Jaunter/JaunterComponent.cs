using Robust.Shared.Prototypes;

namespace Content.Server._Sunrise.Jaunter;

/// <summary>
/// Одноразовый прыжковый маяк: открывает портал к станции, которой принадлежит планета.
/// </summary>
[RegisterComponent, Access(typeof(JaunterSystem))]
public sealed partial class JaunterComponent : Component
{
    /// <summary>
    /// Портал, который открывается под ногами владельца.
    /// </summary>
    [DataField(required: true)]
    public EntProtoId<JaunterPortalComponent> Portal;

    /// <summary>
    /// Выход у маяка станции. Порталом быть не должен, иначе через него пройдут и обратно.
    /// </summary>
    [DataField(required: true)]
    public EntProtoId Exit;

    /// <summary>
    /// Навигационные маяки станции, у которых можно выйти, от самого желанного к запасным.
    /// </summary>
    [DataField(required: true)]
    public List<EntProtoId> Beacons = new();
}
