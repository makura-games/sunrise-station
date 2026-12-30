#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.Shared._Sunrise.Clothing;
using Content.Shared.Clothing.Components;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.DoAfter;
using Content.Shared.Examine;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Inventory;
using Content.Shared.Verbs;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Serialization.TypeSerializers.Implementations;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests._Sunrise.Clothing;

[TestFixture]
public sealed class ClothingMedalsTest : GameTest
{
    private const string Uniform = "ClothingUniformJumpsuitColorGrey";
    private const string SmallUniform = "ClothingUniformJumpsuitArmouredBlack";
    private const string WeddingDress = "ClothingUniformWeddingDressMagnificent";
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

        EntityUid wearer = default;
        EntityUid observer = default;
        EntityUid uniform = default;
        EntityUid first = default;
        EntityUid second = default;
        bool equipped = false;

        await server.WaitPost(() =>
        {
            var inventory = entMan.System<InventorySystem>();

            wearer = entMan.SpawnEntity("MobHuman", testMap.GridCoords);
            observer = entMan.SpawnEntity("MobHuman", testMap.GridCoords);
            uniform = entMan.SpawnEntity(Uniform, testMap.GridCoords);
            first = entMan.SpawnEntity(FirstMedal, testMap.GridCoords);
            second = entMan.SpawnEntity(SecondMedal, testMap.GridCoords);

            equipped = inventory.TryEquip(wearer, uniform, "jumpsuit", force: true);
        });

        await server.WaitAssertion(() =>
        {
            var examine = entMan.System<ExamineSystemShared>();

            Assert.That(equipped, Is.True);
            // Без медалей строки про них нет.
            Assert.That(examine.GetExamineText(wearer, observer).ToMarkup(), Does.Not.Contain(entMan.GetComponent<MetaDataComponent>(first).EntityName));
        });

        bool pickedFirst = false;
        bool attachedFirst = false;
        bool pickedSecond = false;
        bool attachedSecond = false;

        await server.WaitPost(() =>
        {
            var hands = entMan.System<SharedHandsSystem>();
            var medals = entMan.System<ClothingMedalsSystem>();

            pickedFirst = hands.TryPickupAnyHand(wearer, first);
            attachedFirst = medals.TryAttachMedal(uniform, first, wearer);
            pickedSecond = hands.TryPickupAnyHand(wearer, second);
            attachedSecond = medals.TryAttachMedal(uniform, second, wearer);
        });

        await server.WaitAssertion(() =>
        {
            var examine = entMan.System<ExamineSystemShared>();

            Assert.Multiple(() =>
            {
                Assert.That(pickedFirst, Is.True);
                Assert.That(attachedFirst, Is.True);
                Assert.That(pickedSecond, Is.True);
                Assert.That(attachedSecond, Is.True);
            });

            var text = examine.GetExamineText(wearer, observer).ToMarkup();
            Assert.That(text, Does.Contain(entMan.GetComponent<MetaDataComponent>(first).EntityName));
            Assert.That(text, Does.Contain(entMan.GetComponent<MetaDataComponent>(second).EntityName));
        });

        ItemSlot? slot1 = null;
        ItemSlot? slot2 = null;
        bool reattachedFirst = false;
        bool detachedSlot1 = false;

        await server.WaitPost(() =>
        {
            var itemSlots = entMan.System<ItemSlotsSystem>();
            var medals = entMan.System<ClothingMedalsSystem>();

            // Последней считается последняя прикреплённая медаль, даже если у неё меньший номер слота.
            if (itemSlots.TryGetSlot(uniform, "medal1", out slot1) &&
                itemSlots.TryGetSlot(uniform, "medal2", out slot2))
            {
                detachedSlot1 = medals.TryDetachMedal(uniform, slot1, wearer);
                reattachedFirst = medals.TryAttachMedal(uniform, first, wearer);
            }
        });

        await server.WaitAssertion(() =>
        {
            var medals = entMan.System<ClothingMedalsSystem>();

            Assert.Multiple(() =>
            {
                Assert.That(slot1, Is.Not.Null);
                Assert.That(slot2, Is.Not.Null);
                Assert.That(detachedSlot1, Is.True);
                Assert.That(reattachedFirst, Is.True);
            });

            var layers = new List<(string, PrototypeLayerData)>();
            medals.AppendMedalVisuals(uniform, layers);
            var firstRsi = (SpriteSpecifierSerializer.TextureRoot / entMan.GetComponent<ClothingComponent>(first).RsiPath!).ToString();
            Assert.That(layers.Select(l => l.Item2.RsiPath), Is.EqualTo(new[] { firstRsi }));
        });

        bool removedFirst = false;
        bool removedSecond = false;
        bool droppedFirst = false;
        bool droppedSecond = false;

        await server.WaitPost(() =>
        {
            var hands = entMan.System<SharedHandsSystem>();
            var medals = entMan.System<ClothingMedalsSystem>();

            removedFirst = medals.TryDetachMedal(uniform, slot1!, wearer);
            removedSecond = medals.TryDetachMedal(uniform, slot2!, wearer);
            // Снятые медали попадают в руки — сбрасываем их, чтобы строка "Оно держит ..." не мешала проверке осмотра.
            droppedFirst = hands.TryDrop(wearer, first);
            droppedSecond = hands.TryDrop(wearer, second);
        });

        await server.WaitAssertion(() =>
        {
            var examine = entMan.System<ExamineSystemShared>();

            Assert.Multiple(() =>
            {
                Assert.That(removedFirst, Is.True);
                Assert.That(removedSecond, Is.True);
                Assert.That(droppedFirst, Is.True);
                Assert.That(droppedSecond, Is.True);
            });

            var textAfterRemoval = examine.GetExamineText(wearer, observer).ToMarkup();
            Assert.That(textAfterRemoval, Does.Not.Contain(entMan.GetComponent<MetaDataComponent>(first).EntityName));
            Assert.That(textAfterRemoval, Does.Not.Contain(entMan.GetComponent<MetaDataComponent>(second).EntityName));
        });

        EntityUid pocketUniform = default;
        bool pickedForPocket = false;
        bool attachedForPocket = false;
        bool pocketEquipped = false;

        await server.WaitPost(() =>
        {
            var hands = entMan.System<SharedHandsSystem>();
            var inventory = entMan.System<InventorySystem>();
            var medals = entMan.System<ClothingMedalsSystem>();

            pocketUniform = entMan.SpawnEntity(SmallUniform, testMap.GridCoords);
            pickedForPocket = hands.TryPickupAnyHand(wearer, first);
            attachedForPocket = medals.TryAttachMedal(pocketUniform, first, wearer);
            pocketEquipped = inventory.TryEquip(wearer, pocketUniform, "pocket1", force: true);
        });

        await server.WaitAssertion(() =>
        {
            var examine = entMan.System<ExamineSystemShared>();
            var verbSystem = entMan.System<SharedVerbSystem>();

            Assert.Multiple(() =>
            {
                Assert.That(pickedForPocket, Is.True);
                Assert.That(attachedForPocket, Is.True);
                Assert.That(pocketEquipped, Is.True);
                Assert.That(ClothingMedalsSystem.IsSupportedSlot("pocket1"), Is.False);
            });

            // Форма в кармане не должна показывать медали при осмотре и не должна давать вербы экипировки.
            var textWithPocketUniform = examine.GetExamineText(wearer, observer).ToMarkup();
            Assert.That(textWithPocketUniform, Does.Not.Contain(entMan.GetComponent<MetaDataComponent>(first).EntityName));

            // Проверяем от лица самого носителя, т.к. слот pocket1 скрыт от чужих через IsStripHidden.
            var verbs = verbSystem.GetLocalVerbs(wearer, wearer, new List<Type> { typeof(EquipmentVerb) }, out _, force: true);
            var detachText = Loc.GetString("clothing-medal-detach-verb-named", ("medal", first));
            Assert.That(verbs.Any(v => v.Text == detachText), Is.False);
        });
    }

    /// <summary>
    /// Медали на свадебном платье в слоте outerClothing видны и на спрайте, и при осмотре персонажа.
    /// </summary>
    [Test]
    public async Task OuterClothingWeddingDressShowsAttachedMedals()
    {
        var server = Pair.Server;
        var entMan = server.ResolveDependency<IEntityManager>();
        var testMap = await Pair.CreateTestMap();

        EntityUid wearer = default;
        EntityUid observer = default;
        EntityUid dress = default;
        EntityUid medal = default;
        bool equipped = false;
        bool picked = false;
        bool attached = false;

        await server.WaitPost(() =>
        {
            var inventory = entMan.System<InventorySystem>();
            var hands = entMan.System<SharedHandsSystem>();
            var medals = entMan.System<ClothingMedalsSystem>();

            wearer = entMan.SpawnEntity("MobHuman", testMap.GridCoords);
            observer = entMan.SpawnEntity("MobHuman", testMap.GridCoords);
            dress = entMan.SpawnEntity(WeddingDress, testMap.GridCoords);
            medal = entMan.SpawnEntity(FirstMedal, testMap.GridCoords);

            equipped = inventory.TryEquip(wearer, dress, "outerClothing", force: true);
            picked = hands.TryPickupAnyHand(wearer, medal);
            attached = medals.TryAttachMedal(dress, medal, wearer);
        });

        await server.WaitAssertion(() =>
        {
            var examine = entMan.System<ExamineSystemShared>();
            var medals = entMan.System<ClothingMedalsSystem>();

            Assert.Multiple(() =>
            {
                Assert.That(equipped, Is.True);
                Assert.That(picked, Is.True);
                Assert.That(attached, Is.True);
                Assert.That(ClothingMedalsSystem.IsSupportedSlot("outerClothing"), Is.True);
            });

            var text = examine.GetExamineText(wearer, observer).ToMarkup();
            Assert.That(text, Does.Contain(entMan.GetComponent<MetaDataComponent>(medal).EntityName));

            var layers = new List<(string, PrototypeLayerData)>();
            medals.AppendMedalVisuals(dress, layers, "outerClothing");
            var expectedRsi = (SpriteSpecifierSerializer.TextureRoot / entMan.GetComponent<ClothingComponent>(medal).RsiPath!).ToString();
            Assert.That(layers.Select(l => l.Item2.RsiPath), Is.EqualTo(new[] { expectedRsi }));
        });
    }

    /// <summary>
    /// Снятие медали с чужой надетой формы идёт через do-after, а не мгновенно, тогда как прикрепить её можно сразу.
    /// </summary>
    [Test]
    public async Task DetachingMedalFromOtherWearerUsesDoAfter()
    {
        var server = Pair.Server;
        var entMan = server.ResolveDependency<IEntityManager>();
        var timing = server.ResolveDependency<IGameTiming>();
        var testMap = await Pair.CreateTestMap();

        EntityUid wearer = default;
        EntityUid other = default;
        EntityUid uniform = default;
        EntityUid medal = default;
        bool equipped = false;
        bool picked = false;
        bool attached = false;
        bool verbStarted = false;

        await server.WaitPost(() =>
        {
            var hands = entMan.System<SharedHandsSystem>();
            var medals = entMan.System<ClothingMedalsSystem>();
            var inventory = entMan.System<InventorySystem>();
            var verbSystem = entMan.System<SharedVerbSystem>();

            wearer = entMan.SpawnEntity("MobHuman", testMap.GridCoords);
            other = entMan.SpawnEntity("MobHuman", testMap.GridCoords);
            uniform = entMan.SpawnEntity(Uniform, testMap.GridCoords);
            medal = entMan.SpawnEntity(FirstMedal, testMap.GridCoords);

            equipped = inventory.TryEquip(wearer, uniform, "jumpsuit", force: true);
            picked = hands.TryPickupAnyHand(other, medal);
            attached = medals.TryAttachMedal(uniform, medal, other);

            var verbs = verbSystem.GetLocalVerbs(wearer, other, new List<Type> { typeof(EquipmentVerb) }, out _, force: true);
            var detachText = Loc.GetString("clothing-medal-detach-verb-named", ("medal", medal));
            var detachVerb = verbs.SingleOrDefault(v => v.Text == detachText);
            if (detachVerb?.Act != null)
            {
                detachVerb.Act();
                verbStarted = true;
            }
        });

        await server.WaitAssertion(() =>
        {
            var itemSlots = entMan.System<ItemSlotsSystem>();

            Assert.Multiple(() =>
            {
                Assert.That(equipped, Is.True);
                Assert.That(picked, Is.True);
                Assert.That(attached, Is.True);
                Assert.That(verbStarted, Is.True);
            });

            // Сразу после нажатия медаль ещё остаётся на форме, а у снимающего запущен do-after.
            Assert.That(itemSlots.TryGetSlot(uniform, "medal1", out var slot));
            Assert.That(slot!.Item, Is.EqualTo(medal));
            var doAfters = entMan.GetComponent<DoAfterComponent>(other);
            Assert.That(doAfters.DoAfters, Has.Count.EqualTo(1));
        });

        // Ждём дольше базовой 3-секундной задержки снятия с чужой формы, чтобы do-after завершился.
        await server.WaitRunTicks(timing.TickRate * 4);

        await server.WaitAssertion(() =>
        {
            var hands = entMan.System<SharedHandsSystem>();
            var itemSlots = entMan.System<ItemSlotsSystem>();

            Assert.That(itemSlots.TryGetSlot(uniform, "medal1", out var slot));
            Assert.That(slot!.Item, Is.Null);
            Assert.That(hands.IsHolding(other, medal), Is.True);
        });
    }
}
