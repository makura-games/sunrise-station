using Content.Shared._Sunrise.Shipyard.Prototypes;
using Content.Shared.Cargo.Prototypes;
using Content.Shared.Stacks;
using Robust.Shared.Prototypes;

namespace Content.Server._Sunrise.Shipyard.Components;

/// <summary>
/// Хранит общие разовые предложения верфей станции до конца раунда.
/// </summary>
[RegisterComponent]
public sealed partial class ShipyardDiscountsComponent : Component
{
    public readonly Dictionary<ShipyardDiscountPoolKey, Dictionary<ProtoId<ShipyardVesselPrototype>, ShipyardDiscountOffer>> Pools = new();
}

/// <summary>
/// Разделяет предложения по типу верфи и используемому счёту или стековой валюте.
/// </summary>
public readonly record struct ShipyardDiscountPoolKey(
    string VesselGroup,
    ProtoId<StackPrototype>? Currency,
    ProtoId<CargoAccountPrototype>? Account);

/// <summary>
/// Разыгранная скидка с резервом на время доставки и признаком успешного использования.
/// </summary>
public sealed class ShipyardDiscountOffer
{
    public int Percent;
    public EntityUid? ReservedBy;
    public bool Used;
}
