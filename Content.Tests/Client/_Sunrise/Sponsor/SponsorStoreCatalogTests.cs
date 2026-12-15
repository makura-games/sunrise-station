using System;
using System.Collections.Generic;
using System.Linq;
using Content.Client._Sunrise.Sponsor;
using Content.Client._Sunrise.SponsorInventory;
using Content.Shared.Inventory;
using Content.Sunrise.Interfaces.Shared;
using NUnit.Framework;

namespace Content.Tests.Client._Sunrise.Sponsor;

[TestFixture]
[TestOf(typeof(SponsorStoreCatalog))]
public sealed class SponsorStoreCatalogTests
{
    private const string Hat = "test:hat";
    private const string Cloak = "test:cloak";
    private const string Pet = "test:pet";
    private const string Voice = "test:voice";
    private const string Gift = "test:gift";
    private const string Wardrobe = "test:wardrobe";

    private static readonly DateTime Now = new(2026, 12, 8, 12, 0, 0, DateTimeKind.Utc);
    private static readonly StubTextSource Text = new();

    private DateTime _clock;
    private SponsorInventoryCatalog _catalog;

    [SetUp]
    public void SetUp()
    {
        _clock = Now;
        _catalog = new SponsorInventoryCatalog(
            "v1",
            new[]
            {
                Item(Hat, SponsorInventoryItemKind.Equipment, "TestHat", "Hat", 100, description: "A warm hat",
                    rarity: SponsorInventoryRarity.Rare, includedInTiers: new[] { 2 }),
                Item(Cloak, SponsorInventoryItemKind.Equipment, "TestCloak", "Cloak", 50,
                    rarity: SponsorInventoryRarity.Legendary, network: true),
                Item(Pet, SponsorInventoryItemKind.Pet, "TestPet", "Axolotl", 50),
                Item(Voice, SponsorInventoryItemKind.Voice, "TestVoice", "Voice", 10),
                Item(Gift, SponsorInventoryItemKind.Equipment, "TestGift", "Gift", 0, purchasable: false),
            },
            new[]
            {
                // Повтор предмета в составе не должен считаться дважды.
                Pack(Wardrobe, "Wardrobe", 120, Cloak, Hat, Cloak, Hat),
                Pack("test:broken", "Broken", 10, null, Hat, "test:unknown"),
                Pack("test:empty", "Empty", 10, null),
            });
    }

    [Test]
    public void ItemsCategoryListsOnlyPurchasableItems()
    {
        var entries = Build(new SponsorStoreQuery(SponsorStoreCategory.Items));

        Assert.Multiple(() =>
        {
            Assert.That(entries.Select(e => e.Id), Is.EquivalentTo(new[] { Hat, Cloak, Pet, Voice }));
            Assert.That(entries.All(e => e.Kind == SponsorStoreEntryKind.Item), Is.True);
            Assert.That(entries.All(e => e.ItemId == e.Id && e.PackId == null), Is.True);
        });
    }

    [Test]
    public void ItemKindFilterKeepsOnlyThatKind()
    {
        var entries = Build(new SponsorStoreQuery(
            SponsorStoreCategory.Items,
            ItemKind: SponsorInventoryItemKind.Pet));

        Assert.That(entries.Select(e => e.Id), Is.EqualTo(new[] { Pet }));
    }

    [TestCase("hat", Hat)]
    [TestCase("  WARM ", Hat)]
    [TestCase("test:cloak", Cloak)]
    public void SearchMatchesNameDescriptionAndId(string search, string expected)
    {
        var entries = Build(new SponsorStoreQuery(SponsorStoreCategory.Items, Search: search));

        Assert.That(entries.Select(e => e.Id), Is.EqualTo(new[] { expected }));
    }

    [Test]
    public void PackSearchMatchesItemNames()
    {
        Assert.Multiple(() =>
        {
            Assert.That(
                Build(new SponsorStoreQuery(SponsorStoreCategory.Packs, Search: "cloak")).Select(e => e.Id),
                Is.EqualTo(new[] { Wardrobe }));
            Assert.That(Build(new SponsorStoreQuery(SponsorStoreCategory.Packs, Search: "axolotl")), Is.Empty);
        });
    }

    [Test]
    public void EntriesAreOrderedByOwnedThenPriceThenName()
    {
        var entries = Build(new SponsorStoreQuery(SponsorStoreCategory.Items), Entry("1", Voice));

        // Купленный голос уходит в конец, хотя он самый дешёвый; при равной цене порядок задаёт название.
        Assert.That(entries.Select(e => e.Id), Is.EqualTo(new[] { Pet, Cloak, Hat, Voice }));
    }

    [Test]
    public void SortKeepsOwnedLastAndOrdersTheRest()
    {
        Assert.Multiple(() =>
        {
            // При равной редкости раньше идёт дешёвое.
            Assert.That(
                Build(Sorted(SponsorStoreSort.Rarity)).Select(e => e.Id),
                Is.EqualTo(new[] { Cloak, Hat, Voice, Pet }));
            Assert.That(
                Build(Sorted(SponsorStoreSort.Rarity), Entry("1", Cloak)).Select(e => e.Id),
                Is.EqualTo(new[] { Hat, Voice, Pet, Cloak }));
            Assert.That(
                Build(Sorted(SponsorStoreSort.PriceDescending)).Select(e => e.Id),
                Is.EqualTo(new[] { Hat, Pet, Cloak, Voice }));
            Assert.That(
                Build(Sorted(SponsorStoreSort.Name)).Select(e => e.Id),
                Is.EqualTo(new[] { Pet, Cloak, Hat, Voice }));
        });
    }

    [Test]
    public void NotOwnedFilterDropsPermanentlyOwnedItems()
    {
        var entries = Build(
            new SponsorStoreQuery(SponsorStoreCategory.Items, SponsorStoreFilter.NotOwned),
            Entry("1", Hat),
            Entry("2", Cloak, ownershipType: SponsorInventoryOwnershipType.Subscription));

        Assert.That(entries.Select(e => e.Id), Is.EquivalentTo(new[] { Cloak, Pet, Voice }));
    }

    [Test]
    public void ItemFilterNarrowsItemsButNotPacks()
    {
        Assert.Multiple(() =>
        {
            Assert.That(
                Build(new SponsorStoreQuery(SponsorStoreCategory.Items, ItemFilter: item => item.Id == Hat))
                    .Select(e => e.Id),
                Is.EqualTo(new[] { Hat }));
            Assert.That(
                Build(new SponsorStoreQuery(SponsorStoreCategory.Packs, ItemFilter: _ => false)).Select(e => e.Id),
                Is.EqualTo(new[] { Wardrobe }));
        });
    }

    [Test]
    public void SectionCountsCoverOnlySellablePositions()
    {
        var counts = SponsorStoreCatalog.CountSections(
            _catalog,
            item => item.Id == Hat ? SponsorStoreEquipmentGroup.Head : SponsorStoreEquipmentGroup.Other);

        Assert.Multiple(() =>
        {
            Assert.That(counts.Items, Is.EqualTo(4));
            Assert.That(counts.Packs, Is.EqualTo(1));
            Assert.That(counts.Kinds, Is.EquivalentTo(new Dictionary<SponsorInventoryItemKind, int>
            {
                { SponsorInventoryItemKind.Equipment, 2 },
                { SponsorInventoryItemKind.Pet, 1 },
                { SponsorInventoryItemKind.Voice, 1 },
            }));
            Assert.That(counts.EquipmentGroups, Is.EquivalentTo(new Dictionary<SponsorStoreEquipmentGroup, int>
            {
                { SponsorStoreEquipmentGroup.Head, 1 },
                { SponsorStoreEquipmentGroup.Other, 1 },
            }));
            Assert.That(SponsorStoreCatalog.CountSections(_catalog).EquipmentGroups, Is.Empty);
        });
    }

    [TestCase(SlotFlags.INNERCLOTHING, SponsorStoreEquipmentGroup.Uniform)]
    [TestCase(SlotFlags.OUTERCLOTHING | SlotFlags.HEAD, SponsorStoreEquipmentGroup.Outer)]
    [TestCase(SlotFlags.HEAD | SlotFlags.MASK, SponsorStoreEquipmentGroup.Head)]
    [TestCase(SlotFlags.EYES, SponsorStoreEquipmentGroup.Face)]
    [TestCase(SlotFlags.FEET, SponsorStoreEquipmentGroup.Shoes)]
    [TestCase(SlotFlags.POCKET, SponsorStoreEquipmentGroup.Other)]
    [TestCase(SlotFlags.NONE, SponsorStoreEquipmentGroup.Other)]
    public void EquipmentGroupFollowsClothingSlots(SlotFlags slots, SponsorStoreEquipmentGroup expected)
    {
        Assert.That(SponsorStoreCatalog.GetEquipmentGroup(slots), Is.EqualTo(expected));
    }

    [Test]
    public void PurchasableFilterNeedsSufficientKnownBalance()
    {
        var query = new SponsorStoreQuery(SponsorStoreCategory.Items, SponsorStoreFilter.Purchasable, Balance: 60);

        Assert.Multiple(() =>
        {
            Assert.That(Build(query).Select(e => e.Id), Is.EqualTo(new[] { Voice, Pet, Cloak }));
            Assert.That(Build(query, Entry("1", Voice)).Select(e => e.Id), Is.EqualTo(new[] { Pet, Cloak }));
            Assert.That(Build(query with { Balance = null }), Is.Empty);
        });
    }

    [Test]
    public void OwnedFilterKeepsOnlyPermanentlyOwnedItems()
    {
        var entries = Build(
            new SponsorStoreQuery(SponsorStoreCategory.Items, SponsorStoreFilter.Owned),
            Entry("1", Hat),
            Entry("2", Cloak, ownershipType: SponsorInventoryOwnershipType.Subscription));

        Assert.That(entries.Select(e => e.Id), Is.EqualTo(new[] { Hat }));
    }

    [Test]
    public void ItemWithoutEntriesIsNotOwnedAndCanBeBought()
    {
        var entry = ItemEntry(Hat);

        Assert.Multiple(() =>
        {
            Assert.That(entry.State, Is.EqualTo(SponsorStoreOwnershipState.None));
            Assert.That(entry.Owned, Is.False);
            Assert.That(entry.OwnedItemCount, Is.Zero);
            Assert.That(entry.TotalItemCount, Is.EqualTo(1));
            Assert.That(entry.Rarity, Is.EqualTo(SponsorInventoryRarity.Rare));
            Assert.That(entry.IncludedInTiers, Is.EqualTo(new[] { 2 }));
            Assert.That(SponsorStoreCatalog.CanBuy(entry, 100), Is.True);
        });
    }

    [Test]
    public void PermanentEntryMakesItemOwned()
    {
        var entry = ItemEntry(Hat, Entry("1", Hat));

        Assert.Multiple(() =>
        {
            Assert.That(entry.State, Is.EqualTo(SponsorStoreOwnershipState.Owned));
            Assert.That(entry.Owned, Is.True);
            Assert.That(entry.OwnedItemCount, Is.EqualTo(1));
            Assert.That(SponsorStoreCatalog.CanBuy(entry, 1000), Is.False);
        });
    }

    [Test]
    public void SubscriptionEntryLeavesItemPurchasable()
    {
        var entry = ItemEntry(Hat, Entry("1", Hat, ownershipType: SponsorInventoryOwnershipType.Subscription));

        Assert.Multiple(() =>
        {
            Assert.That(entry.State, Is.EqualTo(SponsorStoreOwnershipState.Subscription));
            Assert.That(entry.Owned, Is.False);
            Assert.That(entry.AvailableUntil, Is.Null);
            Assert.That(SponsorStoreCatalog.CanBuy(entry, 100), Is.True);
        });
    }

    [Test]
    public void TemporaryEntryReportsLatestExpiryUntilItPasses()
    {
        var ownership = CreateOwnership(
            Entry("1", Hat, ownershipType: SponsorInventoryOwnershipType.UntilDate, expiresAt: Now.AddHours(1)),
            Entry("2", Hat, ownershipType: SponsorInventoryOwnershipType.UntilDate, expiresAt: Now.AddDays(1)));

        var state = SponsorStoreCatalog.GetItemState(ownership, Hat, out var availableUntil, out _);
        Assert.That(state, Is.EqualTo(SponsorStoreOwnershipState.Temporary));
        Assert.That(availableUntil, Is.EqualTo(Now.AddDays(1)));

        // Снимок тот же, сдвинулись только часы сервера: обе записи истекли.
        _clock = Now.AddDays(1);
        state = SponsorStoreCatalog.GetItemState(ownership, Hat, out availableUntil, out _);
        Assert.That(state, Is.EqualTo(SponsorStoreOwnershipState.None));
        Assert.That(availableUntil, Is.Null);
    }

    [Test]
    public void SuspendedEntryIsUnavailableButStillPurchasable()
    {
        var entry = ItemEntry(
            Hat,
            Entry(
                "1",
                Hat,
                SponsorInventoryEntryStatus.Suspended,
                ownershipType: SponsorInventoryOwnershipType.Subscription));

        Assert.Multiple(() =>
        {
            Assert.That(entry.State, Is.EqualTo(SponsorStoreOwnershipState.Suspended));
            Assert.That(entry.PlaytimeLocked, Is.False);
            Assert.That(SponsorStoreCatalog.CanBuy(entry, 100), Is.True);
        });
    }

    [Test]
    public void EntryClosedByPlaytimeMarksSuspendedItem()
    {
        var locked = Entry("1", Hat, SponsorInventoryEntryStatus.Suspended, SponsorInventoryOwnershipType.Subscription);
        locked.PlaytimeLocked = true;

        var entry = ItemEntry(Hat, locked);
        Assert.Multiple(() =>
        {
            Assert.That(entry.State, Is.EqualTo(SponsorStoreOwnershipState.Suspended));
            Assert.That(entry.PlaytimeLocked, Is.True);
            Assert.That(
                SponsorInventoryUiText.GetSuspendedTextKey(entry.PlaytimeLocked, new SponsorPlaytimeProgress(2, 5)),
                Is.EqualTo(SponsorInventoryUiText.SuspendedPlaytimeHoursKey));
        });

        // Купленная запись делает предмет доступным: подпись о наигранном времени ему уже не нужна.
        var owned = ItemEntry(Hat, locked, Entry("2", Hat));
        Assert.Multiple(() =>
        {
            Assert.That(owned.State, Is.EqualTo(SponsorStoreOwnershipState.Owned));
            Assert.That(owned.PlaytimeLocked, Is.False);
        });
    }

    [TestCase(SponsorInventoryEntryStatus.Expired)]
    [TestCase(SponsorInventoryEntryStatus.Revoked)]
    public void InactiveEntryGivesNoState(SponsorInventoryEntryStatus status)
    {
        Assert.That(ItemEntry(Hat, Entry("1", Hat, status)).State, Is.EqualTo(SponsorStoreOwnershipState.None));
    }

    [Test]
    public void StrongestEntryDefinesItemState()
    {
        var entry = ItemEntry(
            Hat,
            Entry("1", Hat, SponsorInventoryEntryStatus.Suspended, SponsorInventoryOwnershipType.Subscription),
            Entry("2", Hat, ownershipType: SponsorInventoryOwnershipType.UntilDate, expiresAt: Now.AddHours(1)),
            Entry("3", Hat));

        Assert.Multiple(() =>
        {
            Assert.That(entry.State, Is.EqualTo(SponsorStoreOwnershipState.Owned));
            Assert.That(entry.AvailableUntil, Is.Null);
        });
    }

    [Test]
    public void NonPurchasableItemHasNoStoreEntry()
    {
        Assert.That(_catalog.TryGetItem(Gift, out var gift), Is.True);
        Assert.That(SponsorStoreCatalog.CreateItemEntry(gift, CreateOwnership(), Text), Is.Null);
    }

    [Test]
    public void PackCountsOnlyPermanentlyOwnedItems()
    {
        var entry = PackEntry(
            Entry("1", Hat),
            Entry("2", Cloak, ownershipType: SponsorInventoryOwnershipType.Subscription));

        Assert.Multiple(() =>
        {
            Assert.That(entry.Kind, Is.EqualTo(SponsorStoreEntryKind.Pack));
            Assert.That(entry.PackId, Is.EqualTo(Wardrobe));
            Assert.That(entry.ItemId, Is.Null);
            Assert.That(entry.TotalItemCount, Is.EqualTo(2));
            Assert.That(entry.OwnedItemCount, Is.EqualTo(1));
            Assert.That(entry.PartiallyOwned, Is.True);
            Assert.That(entry.Owned, Is.False);

            // Часть набора уже куплена, но набор продаётся целиком и за полную цену.
            Assert.That(entry.Price, Is.EqualTo(120));
            Assert.That(SponsorStoreCatalog.CanBuy(entry, 120), Is.True);
        });
    }

    [Test]
    public void FullyOwnedPackCannotBeBought()
    {
        var entry = PackEntry(Entry("1", Hat), Entry("2", Cloak));

        Assert.Multiple(() =>
        {
            Assert.That(entry.OwnedItemCount, Is.EqualTo(2));
            Assert.That(entry.State, Is.EqualTo(SponsorStoreOwnershipState.Owned));
            Assert.That(entry.PartiallyOwned, Is.False);
            Assert.That(SponsorStoreCatalog.CanBuy(entry, 1000), Is.False);
        });
    }

    [Test]
    public void UntouchedPackIsNotPartiallyOwned()
    {
        var entry = PackEntry();

        Assert.Multiple(() =>
        {
            Assert.That(entry.OwnedItemCount, Is.Zero);
            Assert.That(entry.PartiallyOwned, Is.False);
            Assert.That(entry.State, Is.EqualTo(SponsorStoreOwnershipState.None));
        });
    }

    [Test]
    public void PackAggregatesItsItems()
    {
        var entry = PackEntry();

        Assert.Multiple(() =>
        {
            Assert.That(entry.Items.Select(i => i.Id), Is.EqualTo(new[] { Hat, Cloak }));
            Assert.That(entry.ItemNames, Is.EqualTo(new[] { "Hat", "Cloak" }));
            Assert.That(entry.Rarity, Is.EqualTo(SponsorInventoryRarity.Legendary));

            // Набор действует во всех проектах, только если таковы все его предметы.
            Assert.That(entry.Network, Is.False);
            Assert.That(entry.PreviewItem?.Id, Is.EqualTo(Cloak));
            Assert.That(entry.IncludedInTiers, Is.Empty);
            Assert.That(entry.Description, Is.EqualTo("2 items"));
        });
    }

    [Test]
    public void PacksWithUnknownOrNoItemsAreSkipped()
    {
        var entries = Build(new SponsorStoreQuery(SponsorStoreCategory.Packs));

        Assert.That(entries.Select(e => e.Id), Is.EqualTo(new[] { Wardrobe }));
    }

    [Test]
    public void CanBuyRequiresKnownSufficientBalance()
    {
        var entry = ItemEntry(Hat);

        Assert.Multiple(() =>
        {
            Assert.That(SponsorStoreCatalog.CanBuy(entry, null), Is.False);
            Assert.That(SponsorStoreCatalog.CanBuy(entry, 99), Is.False);
            Assert.That(SponsorStoreCatalog.CanBuy(entry, 100), Is.True);
        });
    }

    private static SponsorStoreQuery Sorted(SponsorStoreSort sort)
    {
        return new SponsorStoreQuery(SponsorStoreCategory.Items, Sort: sort);
    }

    private List<SponsorStoreEntry> Build(
        SponsorStoreQuery query,
        params SponsorInventoryEntry[] entries)
    {
        return SponsorStoreCatalog.Build(_catalog, CreateOwnership(entries), Text, query);
    }

    private SponsorStoreEntry ItemEntry(string itemId, params SponsorInventoryEntry[] entries)
    {
        Assert.That(_catalog.TryGetItem(itemId, out var item), Is.True);
        var entry = SponsorStoreCatalog.CreateItemEntry(item, CreateOwnership(entries), Text);
        Assert.That(entry, Is.Not.Null);
        return entry;
    }

    private SponsorStoreEntry PackEntry(params SponsorInventoryEntry[] entries)
    {
        Assert.That(_catalog.TryGetPack(Wardrobe, out var pack), Is.True);
        var entry = SponsorStoreCatalog.CreatePackEntry(pack, _catalog, CreateOwnership(entries), Text);
        Assert.That(entry, Is.Not.Null);
        return entry;
    }

    private SponsorInventoryOwnership CreateOwnership(params SponsorInventoryEntry[] entries)
    {
        return new SponsorInventoryOwnership(_catalog, entries, () => _clock);
    }

    private static SponsorInventoryItemInfo Item(
        string id,
        SponsorInventoryItemKind kind,
        string prototype,
        string name,
        int price,
        string description = null,
        SponsorInventoryRarity rarity = SponsorInventoryRarity.Standard,
        bool network = false,
        bool purchasable = true,
        int[] includedInTiers = null)
    {
        return new SponsorInventoryItemInfo
        {
            Id = id,
            Kind = kind,
            Prototype = prototype,
            Name = name,
            Description = description,
            Rarity = rarity,
            Network = network,
            Purchasable = purchasable,
            Price = price,
            IncludedInTiers = includedInTiers ?? Array.Empty<int>(),
        };
    }

    private static SponsorInventoryPackInfo Pack(
        string id,
        string name,
        int price,
        string previewItemId,
        params string[] itemIds)
    {
        return new SponsorInventoryPackInfo
        {
            Id = id,
            Name = name,
            Price = price,
            PreviewItemId = previewItemId,
            ItemIds = itemIds,
        };
    }

    private static SponsorInventoryEntry Entry(
        string id,
        string itemId,
        SponsorInventoryEntryStatus status = SponsorInventoryEntryStatus.Active,
        SponsorInventoryOwnershipType ownershipType = SponsorInventoryOwnershipType.Permanent,
        DateTime? expiresAt = null)
    {
        return new SponsorInventoryEntry
        {
            Id = id,
            ItemId = itemId,
            Source = SponsorInventoryEntrySource.Purchase,
            OwnershipType = ownershipType,
            Status = status,
            Scope = SponsorInventoryEntryScope.Projects,
            ExpiresAt = expiresAt,
            GrantedAt = Now.AddDays(-1),
        };
    }

    private sealed class StubTextSource : ISponsorStoreTextSource
    {
        public string GetItemName(SponsorInventoryItemInfo item)
        {
            return item.Name ?? item.Id;
        }

        public string GetItemDescription(SponsorInventoryItemInfo item)
        {
            return item.Description ?? string.Empty;
        }

        public string GetPackName(SponsorInventoryPackInfo pack)
        {
            return pack.Name ?? pack.Id;
        }

        public string GetPackDescription(SponsorInventoryPackInfo pack, int itemCount)
        {
            return pack.Description ?? $"{itemCount} items";
        }
    }
}
