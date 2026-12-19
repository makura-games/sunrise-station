using Content.Shared.Random.Helpers;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Weapons.Ranged.Events;
using Robust.Shared.Timing;

namespace Content.Shared.Weapons.Ranged.Systems;

/// <summary>
/// Выбирает детерминированный вариант снаряда для каждого выстрела.
/// </summary>
public sealed partial class RandomAmmoSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<RandomAmmoComponent, GetAmmoPrototypeEvent>(OnGetAmmoPrototype);
    }

    private void OnGetAmmoPrototype(Entity<RandomAmmoComponent> ent, ref GetAmmoPrototypeEvent args)
    {
        if (ent.Comp.Entries.Count == 0)
            return;

        var totalWeight = 0f;
        foreach (var entry in ent.Comp.Entries)
        {
            if (entry.Weight > 0)
                totalWeight += entry.Weight;
        }

        if (totalWeight <= 0)
            return;

        var seed = SharedRandomExtensions.HashCodeCombine(
            (int) _timing.CurTick.Value,
            GetNetEntity(ent).Id,
            args.ShotIndex);
        var roll = (float) new System.Random(seed).NextDouble() * totalWeight;
        var cumulative = 0f;

        foreach (var entry in ent.Comp.Entries)
        {
            if (entry.Weight <= 0)
                continue;

            cumulative += entry.Weight;
            if (roll < cumulative)
            {
                args.Prototype = entry.Proto;
                return;
            }
        }
    }
}
