#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.Shared._Sunrise.Clothing;
using Content.Shared.Clothing.Components;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.Examine;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Inventory;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._Sunrise.Clothing;

[TestFixture]
public sealed class ClothingMedalsTest : GameTest
{
    private const string Uniform = "ClothingUniformJumpsuitColorGrey";
    private const string FirstMedal = "ClothingNeckGoldmedal";
    private const string SecondMedal = "ClothingNeckBronzeheart";

    /// <summary>
    /// Осмотр персонажа показывает медали, прикреплённые к его форме, и перестаёт показывать их после снятия.
    /// </summary>
    [Test]
    public async Task ExaminingWearerListsAttachedMedals()
    {
        var server = Pair.Server;
        var entMan = server.ResolveDependency<IEntityManager>();
        var testMap = await Pair.CreateTestMap();

        await server.WaitAssertion(() =>
        {
            var hands = entMan.System<SharedHandsSystem>();
            var itemSlots = entMan.System<ItemSlotsSystem>();
            var medals = entMan.System<ClothingMedalsSystem>();
            var inventory = entMan.System<InventorySystem>();
            var examine = entMan.System<ExamineSystemShared>();

            var wearer = entMan.SpawnEntity("MobHuman", testMap.GridCoords);
            var observer = entMan.SpawnEntity("MobHuman", testMap.GridCoords);
            var uniform = entMan.SpawnEntity(Uniform, testMap.GridCoords);
            var first = entMan.SpawnEntity(FirstMedal, testMap.GridCoords);
            var second = entMan.SpawnEntity(SecondMedal, testMap.GridCoords);

            Assert.That(inventory.TryEquip(wearer, uniform, "jumpsuit", force: true));

            // Без медалей строки про них нет.
            Assert.That(examine.GetExamineText(wearer, observer).ToMarkup(), Does.Not.Contain(entMan.GetComponent<MetaDataComponent>(first).EntityName));

            Assert.That(hands.TryPickupAnyHand(wearer, first));
            Assert.That(medals.TryAttachMedal(uniform, first, wearer));
            Assert.That(hands.TryPickupAnyHand(wearer, second));
            Assert.That(medals.TryAttachMedal(uniform, second, wearer));

            var text = examine.GetExamineText(wearer, observer).ToMarkup();
            Assert.That(text, Does.Contain(entMan.GetComponent<MetaDataComponent>(first).EntityName));
            Assert.That(text, Does.Contain(entMan.GetComponent<MetaDataComponent>(second).EntityName));

            // Последней считается последняя прикреплённая медаль, даже если у неё меньший номер слота.
            Assert.That(itemSlots.TryGetSlot(uniform, "medal1", out var slot1));
            Assert.That(itemSlots.TryGetSlot(uniform, "medal2", out var slot2));
            Assert.That(medals.TryDetachMedal(uniform, slot1!, wearer));
            Assert.That(medals.TryAttachMedal(uniform, first, wearer));
            var layers = new List<(string, PrototypeLayerData)>();
            medals.AppendMedalVisuals(uniform, layers);
            var firstRsi = entMan.GetComponent<ClothingComponent>(first).RsiPath;
            Assert.That(layers.Select(l => l.Item2.RsiPath), Is.EqualTo(new[] { firstRsi }));

            Assert.That(medals.TryDetachMedal(uniform, slot1!, wearer));
            Assert.That(medals.TryDetachMedal(uniform, slot2!, wearer));
            // Снятые медали попадают в руки — сбрасываем их, чтобы строка "Оно держит ..." не мешала проверке осмотра.
            Assert.That(hands.TryDrop(wearer, first));
            Assert.That(hands.TryDrop(wearer, second));
            var textAfterRemoval = examine.GetExamineText(wearer, observer).ToMarkup();
            Assert.That(textAfterRemoval, Does.Not.Contain(entMan.GetComponent<MetaDataComponent>(first).EntityName));
            Assert.That(textAfterRemoval, Does.Not.Contain(entMan.GetComponent<MetaDataComponent>(second).EntityName));
        });
    }
}
