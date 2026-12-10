using System;
using System.Linq;
using Content.Client._Sunrise.SponsorInventory;
using Content.Sunrise.Interfaces.Shared;
using NUnit.Framework;

namespace Content.Tests.Client._Sunrise.SponsorInventory;

[TestFixture]
[TestOf(typeof(SponsorInventoryOwnedItems))]
public sealed class SponsorInventoryOwnedItemsTests
{
    private const string Hat = "test:hat";
    private const string Cloak = "test:cloak";
    private const string Voice = "test:voice";
    private const string Pet = "test:pet";
    private const string Badge = "test:badge";
    private const string Crown = "test:crown";

    private static readonly DateTime Now = new(2026, 12, 9, 12, 0, 0, DateTimeKind.Utc);

    private SponsorInventoryCatalog _catalog;

    [SetUp]
    public void SetUp()
    {
        _catalog = new SponsorInventoryCatalog(
            "v1",
            new[]
            {
                Item(Hat, SponsorInventoryItemKind.Equipment, "Hat"),
                Item(Cloak, SponsorInventoryItemKind.Equipment, "Cloak"),
                Item(Voice, SponsorInventoryItemKind.Voice, "Voice"),
                Item(Pet, SponsorInventoryItemKind.Pet, "Axolotl"),
                Item(Badge, SponsorInventoryItemKind.Equipment, "Badge", SponsorInventoryRarity.Rare),
                Item(Crown, SponsorInventoryItemKind.Equipment, "Crown", SponsorInventoryRarity.Legendary),
            },
            Array.Empty<SponsorInventoryPackInfo>());
    }

    [Test]
    public void SeveralEntriesOfOneItemMakeOneCard()
    {
        var owned = Build(
            Entry("1", Hat, ownershipType: SponsorInventoryOwnershipType.Subscription),
            Entry("2", Hat),
            Entry("3", Voice));

        Assert.Multiple(() =>
        {
            Assert.That(owned.Select(o => o.Item.Id), Is.EqualTo(new[] { Hat, Voice }));
            Assert.That(owned[0].Entries.Select(e => e.Id), Is.EquivalentTo(new[] { "1", "2" }));
        });
    }

    [Test]
    public void ExpiredRevokedAndUnknownEntriesAreSkipped()
    {
        var owned = Build(
            Entry("1", Hat, ownershipType: SponsorInventoryOwnershipType.UntilDate, expiresAt: Now.AddHours(-1)),
            Entry("2", Cloak, SponsorInventoryEntryStatus.Revoked),
            Entry("3", "test:unknown"),
            Entry("4", Voice));

        Assert.That(owned.Select(o => o.Item.Id), Is.EqualTo(new[] { Voice }));
    }

    [Test]
    public void SuspendedOnlyItemIsInactiveAndListedLast()
    {
        var owned = Build(
            Entry("1", Hat, SponsorInventoryEntryStatus.Suspended),
            Entry("2", Pet));

        Assert.Multiple(() =>
        {
            Assert.That(owned.Select(o => o.Item.Id), Is.EqualTo(new[] { Pet, Hat }));
            Assert.That(owned[0].Active, Is.True);
            Assert.That(owned[1].Active, Is.False);
        });
    }

    [Test]
    public void ActiveAndPermanentEntriesComeFirst()
    {
        var owned = Build(
            Entry("1", Hat, SponsorInventoryEntryStatus.Suspended),
            Entry("2", Hat, ownershipType: SponsorInventoryOwnershipType.UntilDate, expiresAt: Now.AddDays(1)),
            Entry("3", Hat));

        Assert.Multiple(() =>
        {
            Assert.That(owned.Single().Entries.Select(e => e.Id), Is.EqualTo(new[] { "3", "2", "1" }));

            // Действующая запись делает предмет доступным, даже если другая приостановлена.
            Assert.That(owned.Single().Active, Is.True);
        });
    }

    [Test]
    public void RarerItemsComeFirst()
    {
        var owned = Build(
            Entry("1", Hat),
            Entry("2", Badge),
            Entry("3", Crown, SponsorInventoryEntryStatus.Suspended));

        Assert.That(owned.Select(o => o.Item.Id), Is.EqualTo(new[] { Crown, Badge, Hat }));
    }

    [Test]
    public void KindCountsCountItemsNotEntries()
    {
        var owned = Build(
            Entry("1", Hat),
            Entry("2", Hat, ownershipType: SponsorInventoryOwnershipType.Subscription),
            Entry("3", Cloak),
            Entry("4", Pet));

        var counts = SponsorInventoryOwnedItems.CountByKind(owned);

        Assert.Multiple(() =>
        {
            Assert.That(counts[SponsorInventoryItemKind.Equipment], Is.EqualTo(2));
            Assert.That(counts[SponsorInventoryItemKind.Pet], Is.EqualTo(1));
            Assert.That(counts.ContainsKey(SponsorInventoryItemKind.Voice), Is.False);
        });
    }

    [TestCase(null, "", new[] { Cloak, Hat, Voice })]
    [TestCase(SponsorInventoryItemKind.Equipment, null, new[] { Cloak, Hat })]
    [TestCase(null, "  HAT ", new[] { Hat })]
    [TestCase(null, "test:voice", new[] { Voice })]
    [TestCase(SponsorInventoryItemKind.Voice, "hat", new string[0])]
    public void FilterByKindAndSearch(SponsorInventoryItemKind? kind, string search, string[] expected)
    {
        var owned = Build(Entry("1", Hat), Entry("2", Cloak), Entry("3", Voice));

        var filtered = SponsorInventoryOwnedItems.Filter(owned, kind, search);

        Assert.That(filtered.Select(o => o.Item.Id), Is.EqualTo(expected));
    }

    private System.Collections.Generic.List<SponsorInventoryOwnedItem> Build(params SponsorInventoryEntry[] entries)
    {
        var ownership = new SponsorInventoryOwnership(_catalog, entries, () => Now);
        return SponsorInventoryOwnedItems.Build(ownership, item => item.Name);
    }

    private static SponsorInventoryItemInfo Item(
        string id,
        SponsorInventoryItemKind kind,
        string name,
        SponsorInventoryRarity rarity = SponsorInventoryRarity.Standard)
    {
        return new SponsorInventoryItemInfo
        {
            Id = id,
            Kind = kind,
            Rarity = rarity,
            Prototype = id,
            Name = name,
            Purchasable = true,
            Price = 10,
            IncludedInTiers = Array.Empty<int>(),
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
            ExpiresAt = expiresAt,
            GrantedAt = Now.AddDays(-1),
        };
    }
}
