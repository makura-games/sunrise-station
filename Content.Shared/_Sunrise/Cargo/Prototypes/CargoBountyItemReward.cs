using Content.Shared.Stacks;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

// ReSharper disable once CheckNamespace
namespace Content.Shared.Cargo.Prototypes;

/// <summary>
/// Одна дополнительная награда: количество единиц стека или отдельных сущностей.
/// </summary>
[DataDefinition]
public sealed partial class CargoBountyItemReward : ISerializationHooks
{
    /// <summary>
    /// Тип стека для валюты или материалов. Взаимоисключается с <see cref="Prototype"/>.
    /// </summary>
    [DataField]
    public ProtoId<StackPrototype>? Stack;

    /// <summary>
    /// Прототип отдельных предметов. Взаимоисключается с <see cref="Stack"/>.
    /// </summary>
    [DataField]
    public EntProtoId? Prototype;

    /// <summary>
    /// Количество единиц стека либо отдельных сущностей; должно быть положительным.
    /// </summary>
    [DataField]
    public int Amount = 1;

    void ISerializationHooks.AfterDeserialization()
    {
        if (Stack.HasValue == Prototype.HasValue)
            throw new InvalidOperationException("An item reward must specify exactly one of stack and prototype.");

        if (Amount <= 0)
            throw new InvalidOperationException("An item reward amount must be positive.");
    }
}
