using System.Linq;
using Robust.Shared.Prototypes;

namespace Content.Shared._Sunrise.DmArena;

public static class DmArenaShop
{
    private const int MaxHands = 2;

    /// <summary>
    /// Проверяет бюджет, количество, слоты, руки и патроны.
    /// </summary>
    public static bool IsValid(
        IReadOnlyDictionary<int, DmArenaStoreItem> shop,
        IReadOnlyCollection<int> selection,
        int budget,
        IPrototypeManager prototype)
    {
        // Каждый предмет стоит минимум 1 очко, так отсекаются огромные списки от клиента
        if (selection.Count > budget)
            return false;

        var cost = 0;
        var hands = 0;
        var slots = new HashSet<string>();

        foreach (var group in selection.GroupBy(index => index))
        {
            if (!shop.TryGetValue(group.Key, out var item))
                return false;

            var count = group.Count();
            var gear = prototype.Index(item.Gear);

            if (count > item.MaxCount || count > 1 && (gear.Equipment.Count > 0 || gear.Inhand.Count > 0))
                return false;

            if (gear.Equipment.Keys.Any(slot => !slots.Add(slot)))
                return false;

            hands += gear.Inhand.Count;
            cost += item.Cost * count;
        }

        return cost <= budget && hands <= MaxHands && selection.All(index => HasWeapon(shop, selection, shop[index]));
    }

    /// <summary>
    /// Добавляет предмет, вытесняя занимающие тот же слот или руки.
    /// </summary>
    /// <returns>Новый набор или null, если покупка невозможна.</returns>
    public static List<int>? TryAdd(
        IReadOnlyDictionary<int, DmArenaStoreItem> shop,
        IReadOnlyCollection<int> selection,
        int index,
        int budget,
        IPrototypeManager prototype)
    {
        var result = selection.ToList();
        var gear = prototype.Index(shop[index].Gear);

        if (!result.Contains(index))
        {
            result.RemoveAll(other => prototype.Index(shop[other].Gear).Equipment.Keys.Any(gear.Equipment.ContainsKey));

            while (gear.Inhand.Count + result.Sum(other => prototype.Index(shop[other].Gear).Inhand.Count) > MaxHands)
            {
                var held = result.FindIndex(other => prototype.Index(shop[other].Gear).Inhand.Count > 0);
                if (held < 0)
                    break;

                result.RemoveAt(held);
            }
        }

        result.Add(index);
        RemoveOrphanAmmo(shop, result);

        // Патроны без подходящего оружия убираются вместе с добавляемым предметом
        if (!result.Contains(index))
            return null;

        return IsValid(shop, result, budget, prototype) ? result : null;
    }

    /// <summary>
    /// Меняет переданный список, убирая патроны без оружия; все номера должны быть в shop.
    /// </summary>
    public static void RemoveOrphanAmmo(IReadOnlyDictionary<int, DmArenaStoreItem> shop, List<int> selection)
    {
        selection.RemoveAll(index => !HasWeapon(shop, selection, shop[index]));
    }

    private static bool HasWeapon(
        IReadOnlyDictionary<int, DmArenaStoreItem> shop,
        IReadOnlyCollection<int> selection,
        DmArenaStoreItem item)
    {
        return item.AmmoFor is null or "base" || selection.Any(index => shop[index].AmmoType == item.AmmoFor);
    }
}
