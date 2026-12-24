using Content.Shared.Mining;
using Content.Shared.Random.Helpers;
using Content.Shared.Storage;
using Robust.Shared.Prototypes;

namespace Content.Server._Sunrise.OreVents;

public sealed partial class OreVentSystem
{
    // Раздача руд жилам и добыча в ящики.

    private readonly HashSet<Entity<StorageComponent>> _boxes = new();

    /// <summary>
    /// Выдаёт жиле руды из запаса, общего для всех жил этого вида на карте.
    /// Поэтому каждая руда достаётся заданному числу жил, а не как повезёт.
    /// </summary>
    private void DealOres(Entity<OreVentComponent> ent)
    {
        if (Transform(ent).MapUid is not { } map)
            return;

        var decks = EnsureComp<OreVentPoolComponent>(map).Decks;
        if (!decks.TryGetValue(ent.Comp.Pool, out var deck) || deck.Count == 0)
        {
            deck = new Dictionary<ProtoId<OrePrototype>, float>(ProtoMan.Index(ent.Comp.Pool).Weights);
            decks[ent.Comp.Pool] = deck;
        }

        var cards = 0f;
        foreach (var count in deck.Values)
        {
            cards += count;
        }

        var ventsLeft = MathF.Ceiling(cards / ent.Comp.OreKinds);
        var options = new Dictionary<ProtoId<OrePrototype>, float>(deck);
        var picked = new List<ProtoId<OrePrototype>>();

        // Руду, которая нужна каждой из оставшихся жил, берут сразу: в одной жиле двух одинаковых не бывает.
        foreach (var (ore, count) in deck)
        {
            if (count < ventsLeft)
                continue;

            options.Remove(ore);
            picked.Add(ore);
        }

        while (picked.Count < ent.Comp.OreKinds && _random.TryPickAndTake(options, out var ore))
        {
            picked.Add(ore);
        }

        var yields = ProtoMan.Index(ent.Comp.Yield).Weights;
        foreach (var ore in picked)
        {
            ent.Comp.Ores[ore] = yields.GetValueOrDefault(ore, 1f);

            if (deck[ore] > 1f)
                deck[ore]--;
            else
                deck.Remove(ore);
        }
    }

    /// <summary>
    /// Кладёт очередную порцию руды в ящик рядом. Без ящика и с полными ящиками жила простаивает.
    /// </summary>
    private void ProduceOre(Entity<OreVentComponent> ent)
    {
        if (ent.Comp.Ores.Count == 0)
            return;

        var coordinates = Transform(ent).Coordinates;
        _boxes.Clear();
        _lookup.GetEntitiesInRange(coordinates, ent.Comp.BoxRange, _boxes, LookupFlags.Uncontained);

        // Сумки игроков жила не наполняет.
        _boxes.RemoveWhere(box => _itemQuery.HasComp(box));
        if (_boxes.Count == 0 || ProtoMan.Index(_random.Pick(ent.Comp.Ores)).OreEntity is not { } prototype)
            return;

        var ore = Spawn(prototype, coordinates);
        _stack.SetCount((ore, null), ent.Comp.OutputAmount);

        foreach (var box in _boxes)
        {
            if (!_storage.CanInsert(box, ore, out _, box.Comp))
                continue;

            _storage.Insert(box, ore, out _, storageComp: box.Comp, playSound: false);

            // Вставка удачна, даже если в ящик ушла только часть стопки.
            if (_container.IsEntityInContainer(ore) || _stack.GetCount(ore) == 0)
                return;
        }

        QueueDel(ore);
    }

    private string GetOreNames(OreVentComponent vent)
    {
        var names = new List<string>();
        foreach (var ore in vent.Ores.Keys)
        {
            if (ProtoMan.Index(ore).OreEntity is { } entity)
                names.Add(ProtoMan.Index(entity).Name);
        }

        return string.Join(", ", names);
    }
}
