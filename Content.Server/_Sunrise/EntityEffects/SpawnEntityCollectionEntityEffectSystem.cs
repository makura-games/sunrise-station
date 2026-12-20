using Content.Shared._Sunrise.EntityEffects;
using Content.Shared.EntityEffects;
using Content.Shared.Stacks;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;

namespace Content.Server._Sunrise.EntityEffects;

/// <summary>
/// Создаёт настроенные в прототипе сущности на сервере и объединяет их в стопки.
/// </summary>
public sealed partial class SpawnEntityCollectionEntityEffectSystem : EntityEffectSystem<TransformComponent, SpawnEntityCollection>
{
    [Dependency] private IPrototypeManager _prototypeManager = default!;
    [Dependency] private INetManager _netManager = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private SharedStackSystem _stack = default!;

    protected override void Effect(Entity<TransformComponent> entity, ref EntityEffectEvent<SpawnEntityCollection> args)
    {
        if (!_netManager.IsServer)
            return;

        var collection = _prototypeManager.Index(args.Effect.Collection);
        var random = _random.GetRandom();

        foreach (var entry in collection.Entities)
        {
            var minAmount = entry.MinAmount ?? entry.Amount;
            var maxAmount = entry.MaxAmount ?? entry.Amount;
            if (minAmount < 0 || maxAmount < minAmount)
                continue;

            var amount = (int) MathF.Floor(random.Next(minAmount, maxAmount + 1) * args.Scale);
            while (amount > 0)
            {
                var spawned = SpawnNextToOrDrop(entry.Entity, entity, entity.Comp);
                if (!TryComp<StackComponent>(spawned, out var stack))
                {
                    amount--;
                    continue;
                }

                var stackAmount = Math.Min(amount, _stack.GetMaxCount(stack));
                _stack.SetCount((spawned, stack), stackAmount);
                amount -= stackAmount;
            }
        }

        if (collection.RandomEntities.Count == 0 || collection.RandomAmount <= 0)
            return;

        for (var i = 0; i < (int) MathF.Floor(collection.RandomAmount * args.Scale); i++)
        {
            var prototype = _random.Pick(collection.RandomEntities);
            SpawnNextToOrDrop(prototype, entity, entity.Comp);
        }
    }
}
