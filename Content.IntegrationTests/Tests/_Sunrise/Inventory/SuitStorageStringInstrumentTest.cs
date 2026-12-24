#nullable enable
using System.Collections.Generic;
using System.Numerics;
using Content.IntegrationTests.Fixtures;
using Content.Shared.Armor;
using Content.Shared.Inventory;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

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
        // BaseStringInstrumentClothing: тег StringInstrument + Clothing-слоты back/suitStorage.
        // Все гитары и банджо имеют в RSI состояния equipped-BACKPACK/equipped-SUITSTORAGE;
        // скрипка, альт, виолончель и guitarless frets — только ручные инструменты без этих слотов.
        private const string GuitarProto = "ElectricGuitarInstrument";
        private const string GasTankProto = "OxygenTank";
        // Clothing-слот suitStorage + Item, но без GasTank и без StringInstrument.
        private const string OutsiderProto = "WeaponPistolViper";
        // Тег StringInstrument, но без Clothing-компонента для слота suitStorage.
        private const string NonClothingStringProto = "ViolinInstrument";
        // Свадебное платье: верхняя одежда вне цепочки ClothingOuterBase, компонент добавлен точечно.
        private const string WeddingDressProto = "ClothingUniformWeddingDressBelt";
        // Flesh-жилет чейнджлинга: тоже вне ClothingOuterBase (своя база ChangelingFleshClothingBase).
        private const string FleshVestProto = "ChangelingFleshClothingOuter";
        // Комбинезон и карманный предмет для проверки нескольких зависимых слотов (pocket1/pocket2 от jumpsuit).
        private const string JumpsuitProto = "ClothingUniformJumpsuitCargo";
        private const string PocketItemProto = "Pen";

        /// <summary>
        ///     Проверяет, что струнные инструменты принимаются в suit storage без расширения whitelist до произвольных предметов,
        ///     и что специализированные ограничения (GasTank) сохраняются.
        /// </summary>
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

                void Scenario(string key, string? suitProto, string itemProto, string slot = "suitstorage")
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
                    results[key] = invSystem.CanEquip(human, item, slot, out _);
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
                Scenario("back-guitar", null, GuitarProto, "back");
                Scenario("dress-guitar", WeddingDressProto, GuitarProto);
                Scenario("dress-outsider", WeddingDressProto, OutsiderProto);
                Scenario("flesh-guitar", FleshVestProto, GuitarProto);
                Scenario("flesh-outsider", FleshVestProto, OutsiderProto);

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

                    // Гитара также надевается просто на спину (слот back, без верхней одежды).
                    Assert.That(results["back-guitar"], Is.True, "guitar should fit the back slot");

                    // Точечная верхняя одежда вне ClothingOuterBase: только струнные.
                    Assert.That(results["dress-guitar"], Is.True, "guitar should fit the wedding dress");
                    Assert.That(results["dress-outsider"], Is.False, "outsider must not fit the wedding dress");
                    Assert.That(results["flesh-guitar"], Is.True, "guitar should fit the changeling flesh vest");
                    Assert.That(results["flesh-outsider"], Is.False, "outsider must not fit the changeling flesh vest");

                    // Фактическая экипировка, а не только проверка возможности.
                    Assert.That(results["gastank-guitar-tryequip"], Is.True, "guitar should actually equip into GasTank suit storage");
                });

                var (human, guitar) = eq["gastank-guitar"];
                var invSystem = entMan.System<InventorySystem>();
                Assert.That(invSystem.TryGetSlotEntity(human, "suitstorage", out var stored), Is.True);
                Assert.That(stored, Is.EqualTo(guitar));
            });
        }

        /// <summary>
        ///     Проверяет, что зависимый слот suit storage очищается при удалении верхней одежды
        ///     из контейнера в обход TryUnequip (прямое удаление из контейнера и удаление сущности):
        ///     гитара не остаётся в слоте без одежды и не удаляется вместе с ней.
        /// </summary>
        [Test]
        public async Task SuitStorageClearedWhenOuterClothingRemovedWithoutUnequip()
        {
            var server = Server;
            var entMan = server.EntMan;
            var testMap = await Pair.CreateTestMap();

            var results = new Dictionary<string, bool>();
            var guitars = new Dictionary<string, EntityUid>();
            var jackets = new Dictionary<string, EntityUid>();
            var humans = new Dictionary<string, EntityUid>();

            await server.WaitPost(() =>
            {
                var invSystem = entMan.System<InventorySystem>();
                var containerSystem = entMan.System<SharedContainerSystem>();
                var index = 0;

                void Prepare(string key)
                {
                    var coords = testMap.GridCoords.Offset(new Vector2(index * 4f, 0));
                    index++;

                    var human = entMan.SpawnEntity(HumanProto, coords);
                    var jacket = entMan.SpawnEntity(JacketProto, coords);
                    var guitar = entMan.SpawnEntity(GuitarProto, coords);

                    results[$"{key}-jacket-equipped"] = invSystem.TryEquip(human, jacket, "outerClothing");
                    results[$"{key}-guitar-equipped"] = invSystem.TryEquip(human, guitar, "suitstorage");

                    humans[key] = human;
                    jackets[key] = jacket;
                    guitars[key] = guitar;
                }

                Prepare("container-remove");
                Prepare("delete");

                // Несколько зависимых слотов одного предмета: карманы комбинезона.
                var pocketCoords = testMap.GridCoords.Offset(new Vector2(index * 4f, 0));
                index++;
                var pocketHuman = entMan.SpawnEntity(HumanProto, pocketCoords);
                var jumpsuit = entMan.SpawnEntity(JumpsuitProto, pocketCoords);
                var pen1 = entMan.SpawnEntity(PocketItemProto, pocketCoords);
                var pen2 = entMan.SpawnEntity(PocketItemProto, pocketCoords);
                results["pockets-jumpsuit-equipped"] = invSystem.TryEquip(pocketHuman, jumpsuit, "jumpsuit");
                results["pocket1-equipped"] = invSystem.TryEquip(pocketHuman, pen1, "pocket1");
                results["pocket2-equipped"] = invSystem.TryEquip(pocketHuman, pen2, "pocket2");
                invSystem.TryGetSlotContainer(pocketHuman, "jumpsuit", out var jumpsuitContainer, out _);
                results["pockets-removed-performed"] = containerSystem.Remove(jumpsuit, jumpsuitContainer!);
                results["pocket1-empty"] = !invSystem.TryGetSlotEntity(pocketHuman, "pocket1", out _);
                results["pocket2-empty"] = !invSystem.TryGetSlotEntity(pocketHuman, "pocket2", out _);
                results["pocket1-exists"] = entMan.EntityExists(pen1);
                results["pocket2-exists"] = entMan.EntityExists(pen2);
                results["pocket1-in-container"] = containerSystem.TryGetContainingContainer(pen1, out _);
                results["pocket2-in-container"] = containerSystem.TryGetContainingContainer(pen2, out _);

                // Прямое удаление верхней одежды из слота, минуя TryUnequip.
                invSystem.TryGetSlotContainer(humans["container-remove"], "outerClothing", out var outerContainer, out _);
                results["container-remove-performed"] = containerSystem.Remove(jackets["container-remove"], outerContainer!);

                // Удаление сущности верхней одежды целиком.
                entMan.DeleteEntity(jackets["delete"]);

                foreach (var key in new[] { "container-remove", "delete" })
                {
                    results[$"{key}-slot-empty"] = !invSystem.TryGetSlotEntity(humans[key], "suitstorage", out _);
                    results[$"{key}-guitar-exists"] = entMan.EntityExists(guitars[key]);
                    results[$"{key}-guitar-in-container"] = containerSystem.TryGetContainingContainer(guitars[key], out _);
                }
            });

            await server.WaitAssertion(() =>
            {
                Assert.Multiple(() =>
                {
                    // Сама одежда и гитара изначально надеты — иначе сценарии ниже бессмысленны.
                    Assert.That(results["container-remove-jacket-equipped"], Is.True);
                    Assert.That(results["container-remove-guitar-equipped"], Is.True);
                    Assert.That(results["delete-jacket-equipped"], Is.True);
                    Assert.That(results["delete-guitar-equipped"], Is.True);

                    // Удаление одежды из контейнера выполнилось.
                    Assert.That(results["container-remove-performed"], Is.True);

                    // Слот suit storage пуст, а гитара жива и больше не в контейнере.
                    Assert.That(results["container-remove-slot-empty"], Is.True, "гитара осталась в suit storage после удаления куртки из контейнера");
                    Assert.That(results["delete-slot-empty"], Is.True, "гитара осталась в suit storage после удаления куртки");
                    Assert.That(results["container-remove-guitar-exists"], Is.True);
                    Assert.That(results["delete-guitar-exists"], Is.True);
                    Assert.That(results["container-remove-guitar-in-container"], Is.False);
                    Assert.That(results["delete-guitar-in-container"], Is.False);

                    // Оба кармана очищены при удалении комбинезона, предметы сохранены.
                    Assert.That(results["pockets-jumpsuit-equipped"], Is.True);
                    Assert.That(results["pocket1-equipped"], Is.True);
                    Assert.That(results["pocket2-equipped"], Is.True);
                    Assert.That(results["pockets-removed-performed"], Is.True);
                    Assert.That(results["pocket1-empty"], Is.True, "предмет остался в pocket1 после удаления комбинезона");
                    Assert.That(results["pocket2-empty"], Is.True, "предмет остался в pocket2 после удаления комбинезона");
                    Assert.That(results["pocket1-exists"], Is.True);
                    Assert.That(results["pocket2-exists"], Is.True);
                    Assert.That(results["pocket1-in-container"], Is.False);
                    Assert.That(results["pocket2-in-container"], Is.False);
                });
            });
        }
    }
}
