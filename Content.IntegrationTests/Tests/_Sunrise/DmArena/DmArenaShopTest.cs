#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Shared._Sunrise.DmArena;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._Sunrise.DmArena;

/// <summary>
/// Проверки магазина арены.
/// </summary>
[TestFixture]
public sealed class DmArenaShopTest : GameTest
{
    private static readonly EntProtoId RuleId = "SunriseDmArenaRule";

    [SidedDependency(Side.Server)]
    private readonly IComponentFactory _sCompFact = null!;

    /// <summary>
    /// Каждый товар покупается в пределах лимита.
    /// </summary>
    [Test]
    [Description("every shop item is affordable and is rejected when the budget is one point short")]
    public async Task EveryItemRespectsBudget()
    {
        await Server.WaitAssertion(() =>
        {
            var (rule, shop) = GetShop();

            using (Assert.EnterMultipleScope())
            {
                foreach (var (index, item) in shop)
                {
                    var selection = new List<int> { index };

                    if (item.AmmoFor is not (null or "base"))
                        selection.Insert(0, shop.First(x => x.Value.AmmoType == item.AmmoFor).Key);

                    var cost = selection.Sum(x => shop[x].Cost);

                    Assert.That(SProtoMan.HasIndex(item.Sprite), $"{item.Gear}: нет {item.Sprite}");
                    Assert.That(item.Cost, Is.Positive, $"{item.Gear}: бесплатный товар");
                    Assert.That(DmArenaShop.IsValid(shop, selection, rule.Budget, SProtoMan), $"{item.Gear} не купить");
                    Assert.That(DmArenaShop.IsValid(shop, selection, cost - 1, SProtoMan), Is.False,
                        $"{item.Gear} куплен сверх лимита");
                }
            }
        });
    }

    /// <summary>
    /// Каждый набор укладывается в бюджет.
    /// </summary>
    [Test]
    [Description("every ready-made set can be bought within the budget")]
    public async Task EverySetFitsBudget()
    {
        await Server.WaitAssertion(() =>
        {
            var (rule, shop) = GetShop();

            using (Assert.EnterMultipleScope())
            {
                foreach (var set in rule.Sets)
                {
                    var selection = set.Items.Select(gear => shop.Single(x => x.Value.Gear == gear).Key).ToList();

                    Assert.That(DmArenaShop.IsValid(shop, selection, rule.Budget, SProtoMan), $"{set.Name} не купить");
                }
            }
        });
    }

    /// <summary>
    /// Неверные покупки отклоняются.
    /// </summary>
    [Test]
    [Description("rejects purchases that break item count, slot, ammo or catalogue limits")]
    public async Task InvalidPurchasesAreRejected()
    {
        await Server.WaitAssertion(() =>
        {
            var (_, shop) = GetShop();
            const int budget = 1000;

            var single = shop.First(x => x.Value.MaxCount == 1 && x.Value.AmmoFor == null).Key;
            var ammo = shop.First(x => x.Value.AmmoFor is not (null or "base")).Key;
            var sameSlot = shop
                .SelectMany(x => SProtoMan.Index(x.Value.Gear).Equipment.Keys.Select(slot => (slot, x.Key)))
                .GroupBy(x => x.slot)
                .First(x => x.Count() > 1)
                .Select(x => x.Key)
                .Take(2)
                .ToList();

            using (Assert.EnterMultipleScope())
            {
                Assert.That(DmArenaShop.IsValid(shop, [single, single], budget, SProtoMan), Is.False, "лимит штук");
                Assert.That(DmArenaShop.IsValid(shop, sameSlot, budget, SProtoMan), Is.False, "один слот");
                Assert.That(DmArenaShop.IsValid(shop, [ammo], budget, SProtoMan), Is.False, "патроны без оружия");
                Assert.That(DmArenaShop.IsValid(shop, [-1], budget, SProtoMan), Is.False, "нет такого товара");
            }
        });
    }

    /// <summary>
    /// Добавление товара не ломает выбор.
    /// </summary>
    [Test]
    [Description("adding a weapon replaces the one in its slot and drops ammo that no longer fits")]
    public async Task AddingItemKeepsSelectionValid()
    {
        await Server.WaitAssertion(() =>
        {
            var (_, shop) = GetShop();
            const int budget = 1000;

            var weapon = shop.First(x => shop.Values.Any(a => a.AmmoFor == x.Value.AmmoType && a.AmmoFor != null)).Key;
            var ammo = shop.First(x => x.Value.AmmoFor == shop[weapon].AmmoType).Key;
            var slots = SProtoMan.Index(shop[weapon].Gear).Equipment.Keys.ToList();
            var other = shop.First(x => x.Value.AmmoType != null
                    && x.Value.AmmoType != shop[weapon].AmmoType
                    && SProtoMan.Index(x.Value.Gear).Equipment.Keys.Any(slots.Contains))
                .Key;

            using (Assert.EnterMultipleScope())
            {
                Assert.That(DmArenaShop.TryAdd(shop, [weapon], ammo, budget, SProtoMan),
                    Is.EqualTo(new List<int> { weapon, ammo }), "патроны к оружию");
                Assert.That(DmArenaShop.TryAdd(shop, [weapon, ammo], other, budget, SProtoMan),
                    Is.EqualTo(new List<int> { other }), "замена оружия");
                Assert.That(DmArenaShop.TryAdd(shop, [], ammo, budget, SProtoMan), Is.Null, "патроны без оружия");
                Assert.That(DmArenaShop.TryAdd(shop, [], weapon, shop[weapon].Cost - 1, SProtoMan), Is.Null, "лимит");
            }
        });
    }

    private (DmArenaRuleComponent Rule, Dictionary<int, DmArenaStoreItem> Shop) GetShop()
    {
        Assert.That(
            SProtoMan.Index(RuleId).TryGetComponent<DmArenaRuleComponent>(out var rule, _sCompFact));

        return (rule!, rule!.ShopItems.Index().ToDictionary(x => x.Index, x => x.Item));
    }
}
