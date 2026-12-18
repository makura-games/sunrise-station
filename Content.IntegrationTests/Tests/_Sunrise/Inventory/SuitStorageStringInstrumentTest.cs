#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Fixtures;
using Content.Shared.Armor;
using Content.Shared.Clothing.Components;
using Content.Shared.Inventory;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._Sunrise.Inventory
{
    /// <summary>
    ///     Верхняя одежда должна принимать струнные инструменты в suit storage: обычная одежда с suit storage — как раньше,
    ///     специализированная GasTank-одежда — наряду с газовыми баллонами, а куртки и другая верхняя одежда без suit storage —
    ///     только струнные инструменты, без расширения до произвольных предметов.
    ///     Проверяет реальные прототипы через <see cref="InventorySystem.CanEquip"/> / TryEquip.
    /// </summary>
    [TestFixture]
    public sealed class SuitStorageStringInstrumentTest : GameTest
    {
        private const string HumanProto = "MobHuman";
        // AllowSuitStorageClothing: whitelist по умолчанию (Item).
        private const string NormalSuitProto = "ClothingOuterArmorHeavy";
        // AllowSuitStorageClothingGasTanks: whitelist, ограниченный только GasTank.
        private const string GasTankSuitProto = "ClothingOuterVestTank";
        // Внук AllowSuitStorageClothingGasTanks через ClothingOuterWizardBase.
        private const string NestedGasTankSuitProto = "ClothingOuterWizard";
        // Бомбер через ClothingOuterStorageBase: раньше suit storage у него не было вовсе.
        private const string JacketProto = "ClothingOuterCoatBomber";
        // Худи напрямую от ClothingOuterBase.
        private const string HoodieProto = "ClothingOuterHoodieBlack";
        // Зимнее пальто через ClothingOuterJacketBase.
        private const string WinterCoatProto = "ClothingOuterWinterCoat";
        // Бронированный бомбер: ClothingOuterStorageBase стоит первым родителем, whitelist при этом должен остаться Item.
        private const string ArmoredBomberProto = "ClothingOuterAerostaticBomberJacketArmored";
        // Бронированный тренч детектива: Item-whitelist через ClothingOuterArmorBase.
        private const string DetectiveCoatProto = "ClothingOuterCoatDetective";
        // BaseStringInstrumentClothing: тег StringInstrument + Clothing-слот suitStorage.
        private const string GuitarProto = "ElectricGuitarInstrument";
        private const string GasTankProto = "OxygenTank";
        // Clothing-слот suitStorage + Item, но без GasTank и без StringInstrument.
        private const string OutsiderProto = "WeaponPistolViper";
        // Тег StringInstrument, но без Clothing-компонента для слота suitStorage.
        private const string NonClothingStringProto = "ViolinInstrument";

        [Test]
        public async Task StringInstrumentFitsSuitStorageWithoutWideningWhitelists()
        {
            var server = Server;
            var entMan = server.EntMan;
            var testMap = await Pair.CreateTestMap();

            var results = new Dictionary<string, bool>();
            var equippedSuits = new Dictionary<string, bool>();
            var whitelists = new Dictionary<string, string?[]>();
            var eq = new Dictionary<string, (EntityUid Human, EntityUid Item)>();

            await server.WaitPost(() =>
            {
                var invSystem = entMan.System<InventorySystem>();
                var index = 0;

                EntityUid SpawnItem(string proto, EntityCoordinates coords)
                    => entMan.SpawnEntity(proto, coords);

                void Scenario(string key, string? suitProto, string itemProto)
                {
                    var coords = testMap.GridCoords.Offset(new Vector2(index * 4f, 0));
                    index++;

                    var human = entMan.SpawnEntity(HumanProto, coords);
                    if (suitProto != null)
                    {
                        var suit = entMan.SpawnEntity(suitProto, coords);
                        equippedSuits[key] = invSystem.TryEquip(human, suit, "outerClothing");
                        if (entMan.TryGetComponent<AllowSuitStorageComponent>(suit, out var suitStorage))
                        {
                            whitelists[key] = new[]
                            {
                                suitStorage.Whitelist?.Components == null
                                    ? null
                                    : string.Join(",", suitStorage.Whitelist.Components),
                                suitStorage.Whitelist?.Tags == null
                                    ? null
                                    : string.Join(",", suitStorage.Whitelist.Tags),
                            };
                        }
                    }

                    var item = SpawnItem(itemProto, coords);
                    results[key] = invSystem.CanEquip(human, item, "suitstorage", out _);
                    eq[key] = (human, item);
                }

                Scenario("normal-guitar", NormalSuitProto, GuitarProto);
                Scenario("normal-gastank", NormalSuitProto, GasTankProto);
                Scenario("normal-outsider", NormalSuitProto, OutsiderProto);
                Scenario("gastank-guitar", GasTankSuitProto, GuitarProto);
                Scenario("gastank-gastank", GasTankSuitProto, GasTankProto);
                Scenario("gastank-outsider", GasTankSuitProto, OutsiderProto);
                Scenario("nested-guitar", NestedGasTankSuitProto, GuitarProto);
                Scenario("nested-outsider", NestedGasTankSuitProto, OutsiderProto);
                Scenario("no-suit-guitar", null, GuitarProto);
                Scenario("normal-violin", NormalSuitProto, NonClothingStringProto);
                Scenario("jacket-guitar", JacketProto, GuitarProto);
                Scenario("jacket-gastank", JacketProto, GasTankProto);
                Scenario("jacket-outsider", JacketProto, OutsiderProto);
                Scenario("hoodie-guitar", HoodieProto, GuitarProto);
                Scenario("hoodie-outsider", HoodieProto, OutsiderProto);
                Scenario("winter-guitar", WinterCoatProto, GuitarProto);
                Scenario("armoredbomber-guitar", ArmoredBomberProto, GuitarProto);
                Scenario("armoredbomber-outsider", ArmoredBomberProto, OutsiderProto);
                Scenario("detective-guitar", DetectiveCoatProto, GuitarProto);
                Scenario("detective-outsider", DetectiveCoatProto, OutsiderProto);

                // Сквозная проверка: реально экипируем гитару в специализированную одежду.
                var (human, guitar) = eq["gastank-guitar"];
                results["gastank-guitar-tryequip"] = invSystem.TryEquip(human, guitar, "suitstorage");
            });

            await server.WaitAssertion(() =>
            {
                Assert.Multiple(() =>
                {
                    // Сама одежда должна надеваться, иначе сценарии ниже бессмысленны.
                    Assert.That(equippedSuits.Values, Is.All.True, "outer clothing failed to equip");

                    // Состав whitelist на заспавненных сущностях одежды.
                    Assert.That(whitelists["normal-guitar"], Is.EqualTo(new string?[] { "Item", "StringInstrument" }));
                    Assert.That(whitelists["gastank-guitar"], Is.EqualTo(new string?[] { "GasTank", "StringInstrument" }));
                    Assert.That(whitelists["nested-guitar"], Is.EqualTo(new string?[] { "GasTank", "StringInstrument" }));
                    // У курток компонентов в whitelist нет — разрешены только струнные по тегу.
                    Assert.That(whitelists["jacket-guitar"], Is.EqualTo(new string?[] { null, "StringInstrument" }));
                    Assert.That(whitelists["hoodie-guitar"], Is.EqualTo(new string?[] { null, "StringInstrument" }));
                    // Бронированный бомбер и тренч детектива сохраняют Item-whitelist, несмотря на StorageBase первым родителем.
                    Assert.That(whitelists["armoredbomber-guitar"], Is.EqualTo(new string?[] { "Item", "StringInstrument" }));
                    Assert.That(whitelists["detective-guitar"], Is.EqualTo(new string?[] { "Item", "StringInstrument" }));

                    // Обычный suit storage: поведение не изменилось (любой Item).
                    Assert.That(results["normal-guitar"], Is.True, "guitar should fit ordinary suit storage");
                    Assert.That(results["normal-gastank"], Is.True, "gas tank should fit ordinary suit storage");
                    Assert.That(results["normal-outsider"], Is.True, "ordinary whitelist is Item-based and must stay unchanged");

                    // Специализированный GasTank suit storage: гитары добавлены, посторонние предметы по-прежнему отклоняются.
                    Assert.That(results["gastank-guitar"], Is.True, "guitar should fit GasTank-restricted suit storage");
                    Assert.That(results["gastank-gastank"], Is.True, "gas tank should still fit GasTank-restricted suit storage");
                    Assert.That(results["gastank-outsider"], Is.False, "outsider without GasTank/StringInstrument must stay rejected");

                    // Вложенный прототип сохраняет своё специализированное ограничение, гитары при этом разрешены.
                    Assert.That(results["nested-guitar"], Is.True, "guitar should fit nested GasTank suit storage");
                    Assert.That(results["nested-outsider"], Is.False, "nested GasTank suit storage must keep rejecting outsiders");

                    // Без suit storage вообще.
                    Assert.That(results["no-suit-guitar"], Is.False, "guitar must not fit without outer clothing");

                    // Один только тег в whitelist не обходит требование Clothing-слота.
                    Assert.That(results["normal-violin"], Is.False, "violin has no suitStorage clothing slot");

                    // Куртки и другая верхняя одежда без suit storage: только струнные инструменты.
                    Assert.That(results["jacket-guitar"], Is.True, "guitar should fit a jacket");
                    Assert.That(results["jacket-gastank"], Is.False, "gas tank must not fit a plain jacket");
                    Assert.That(results["jacket-outsider"], Is.False, "outsider must not fit a plain jacket");
                    Assert.That(results["hoodie-guitar"], Is.True, "guitar should fit a hoodie");
                    Assert.That(results["hoodie-outsider"], Is.False, "outsider must not fit a hoodie");
                    Assert.That(results["winter-guitar"], Is.True, "guitar should fit a winter coat");

                    // Бронированные куртки сохраняют свой обычный Item-whitelist.
                    Assert.That(results["armoredbomber-guitar"], Is.True, "guitar should fit the armored bomber jacket");
                    Assert.That(results["armoredbomber-outsider"], Is.True, "armored bomber jacket must keep its Item whitelist");
                    Assert.That(results["detective-guitar"], Is.True, "guitar should fit the detective trenchcoat");
                    Assert.That(results["detective-outsider"], Is.True, "detective trenchcoat must keep its Item whitelist");

                    // Фактическая экипировка, а не только проверка возможности.
                    Assert.That(results["gastank-guitar-tryequip"], Is.True, "guitar should actually equip into GasTank suit storage");
                });

                var (human, guitar) = eq["gastank-guitar"];
                var invSystem = entMan.System<InventorySystem>();
                Assert.That(invSystem.TryGetSlotEntity(human, "suitstorage", out var stored), Is.True);
                Assert.That(stored, Is.EqualTo(guitar));
            });
        }

        [Test]
        public async Task AllOuterClothingAllowsStringInstrumentsInSuitStorage()
        {
            var server = Server;
            var entMan = server.EntMan;
            var testMap = await Pair.CreateTestMap();
            var violations = new List<string>();

            await server.WaitAssertion(() =>
            {
                var protoMan = server.ResolveDependency<IPrototypeManager>();

                // Проверяем все конкретные прототипы со слотом outerClothing:
                // у каждого должен быть AllowSuitStorage именно со струнными,
                // а компоненты whitelist — только Item, только GasTank или отсутствовать.
                var protos = protoMan.EnumeratePrototypes<EntityPrototype>()
                    .Where(p => !p.Abstract)
                    .Where(p => p.TryComp<ClothingComponent>(out var clothing, entMan.ComponentFactory) &&
                                clothing.Slots.HasFlag(SlotFlags.OUTERCLOTHING))
                    .ToList();

                Assert.That(protos, Is.Not.Empty, "no outer clothing prototypes found");

                foreach (var proto in protos)
                {
                    var uid = entMan.SpawnEntity(proto.ID, testMap.GridCoords);
                    if (!entMan.TryGetComponent<AllowSuitStorageComponent>(uid, out var suitStorage))
                    {
                        violations.Add($"{proto.ID}: нет AllowSuitStorage");
                    }
                    else
                    {
                        var tags = suitStorage.Whitelist?.Tags;
                        if (tags == null || !tags.Contains("StringInstrument"))
                            violations.Add($"{proto.ID}: в whitelist нет тега StringInstrument");

                        var components = suitStorage.Whitelist?.Components;
                        var allowedComponents = components == null ||
                                                components.Length == 0 ||
                                                components.SequenceEqual(new[] { "Item" }) ||
                                                components.SequenceEqual(new[] { "GasTank" });
                        if (!allowedComponents)
                            violations.Add($"{proto.ID}: неожиданные компоненты whitelist [{string.Join(",", components!)}]");
                    }
                    entMan.DeleteEntity(uid);
                }
            });

            Assert.That(violations, Is.Empty, string.Join(Environment.NewLine, violations));
        }
    }
}
