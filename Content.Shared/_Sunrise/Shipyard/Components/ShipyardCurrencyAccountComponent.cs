using Content.Shared.Stacks;
using Robust.Shared.Prototypes;

namespace Content.Shared._Sunrise.Shipyard.Components;

/// <summary>
/// Общие для консолей станции балансы верфи, разделённые по типам стековой валюты.
/// </summary>
[RegisterComponent]
public sealed partial class ShipyardCurrencyAccountComponent : Component
{
    /// <summary>
    /// Число внесённых единиц каждой валюты; отсутствие записи означает нулевой баланс.
    /// </summary>
    [DataField]
    public Dictionary<ProtoId<StackPrototype>, int> Balances = new();
}
