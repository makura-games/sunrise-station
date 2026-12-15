using System;
using System.Linq;
using Content.Sunrise.Interfaces.Shared;
using NUnit.Framework;

namespace Content.Tests.Shared._Sunrise.SponsorInventory;

[TestFixture]
[TestOf(typeof(SponsorInventoryOwnership))]
public sealed class SponsorInventoryOwnershipTests
{
    private const string Hat = "test:hat";
    private const string Pet = "test:pet";
    private const string Theme = "test:theme";

    private static readonly DateTime Now = new(2026, 12, 8, 12, 0, 0, DateTimeKind.Utc);

    private DateTime _clock;

    [SetUp]
    public void SetUp()
    {
        _clock = Now;
    }

    [Test]
    public void ActiveEntryMakesItemAndPrototypeAvailable()
    {
        var ownership = CreateOwnership(Entry("1", Hat));

        Assert.Multiple(() =>
        {
            Assert.That(ownership.IsItemAvailable(Hat), Is.True);
            Assert.That(ownership.IsPrototypeAvailable(SponsorInventoryItemKind.Equipment, "TestHat"), Is.True);

            // Тот же идентификатор прототипа другого вида — другой предмет каталога.
            Assert.That(ownership.IsPrototypeAvailable(SponsorInventoryItemKind.Pet, "TestHat"), Is.False);
            Assert.That(ownership.IsItemAvailable(Pet), Is.False);
            Assert.That(ownership.GetEntries(Hat).Count, Is.EqualTo(1));
            Assert.That(ownership.GetEntries(Pet), Is.Empty);
        });
    }

    [Test]
    public void SuspendedEntryIsKeptButGrantsNothing()
    {
        var ownership = CreateOwnership(Entry("1", Pet, status: SponsorInventoryEntryStatus.Suspended));

        Assert.Multiple(() =>
        {
            Assert.That(ownership.IsItemAvailable(Pet), Is.False);
            Assert.That(ownership.IsPrototypeAvailable(SponsorInventoryItemKind.Pet, "TestPet"), Is.False);
            Assert.That(ownership.GetEntries(Pet).Count, Is.EqualTo(1));
            Assert.That(ownership.Entries.Count, Is.EqualTo(1));
        });
    }

    [TestCase(SponsorInventoryEntryStatus.Expired)]
    [TestCase(SponsorInventoryEntryStatus.Revoked)]
    public void InactiveStatusGrantsNothing(SponsorInventoryEntryStatus status)
    {
        var ownership = CreateOwnership(Entry("1", Hat, status: status));

        Assert.That(ownership.IsItemAvailable(Hat), Is.False);
    }

    [Test]
    public void ExpiryIsCheckedAtTheMomentOfTheQuestion()
    {
        var ownership = CreateOwnership(Entry(
            "1",
            Theme,
            ownershipType: SponsorInventoryOwnershipType.UntilDate,
            expiresAt: Now.AddHours(1)));

        Assert.That(ownership.IsItemAvailable(Theme), Is.True);
        Assert.That(ownership.GetAvailablePrototypes(SponsorInventoryItemKind.GhostTheme), Is.EqualTo(new[] { "TestTheme" }));

        // Снимок тот же, сдвинулись только часы сервера: запись истекла без пересборки.
        _clock = Now.AddHours(1);

        Assert.Multiple(() =>
        {
            Assert.That(ownership.IsItemAvailable(Theme), Is.False);
            Assert.That(ownership.IsPrototypeAvailable(SponsorInventoryItemKind.GhostTheme, "TestTheme"), Is.False);
            Assert.That(ownership.GetAvailablePrototypes(SponsorInventoryItemKind.GhostTheme), Is.Empty);
            Assert.That(ownership.GetEntries(Theme).Count, Is.EqualTo(1));
        });
    }

    [Test]
    public void OneActiveEntryAmongSeveralIsEnough()
    {
        var ownership = CreateOwnership(
            Entry("1", Hat, status: SponsorInventoryEntryStatus.Suspended),
            Entry("2", Hat, ownershipType: SponsorInventoryOwnershipType.UntilDate, expiresAt: Now.AddDays(-1)),
            Entry("3", Hat, source: SponsorInventoryEntrySource.Subscription, ownershipType: SponsorInventoryOwnershipType.Subscription));

        Assert.Multiple(() =>
        {
            Assert.That(ownership.IsItemAvailable(Hat), Is.True);
            Assert.That(ownership.GetEntries(Hat).Count, Is.EqualTo(3));

            // Подписочная запись даёт доступ, но предмет не считается купленным навсегда.
            Assert.That(ownership.IsOwnedPermanently(Hat), Is.False);
        });

        var purchased = ownership.WithEntries(new[] { Entry("4", Hat) });

        Assert.Multiple(() =>
        {
            Assert.That(purchased.IsOwnedPermanently(Hat), Is.True);
            Assert.That(purchased.GetEntries(Hat).Count, Is.EqualTo(4));
            Assert.That(ownership.GetEntries(Hat).Count, Is.EqualTo(3));
        });
    }

    [Test]
    public void EntryForItemOutsideCatalogGrantsNothing()
    {
        var ownership = CreateOwnership(Entry("1", "test:unknown"));

        Assert.Multiple(() =>
        {
            Assert.That(ownership.IsItemAvailable("test:unknown"), Is.False);
            Assert.That(ownership.GetEntries("test:unknown").Count, Is.EqualTo(1));
        });
    }

    [Test]
    public void WithEntriesReplacesEntryWithSameId()
    {
        var ownership = CreateOwnership(Entry("1", Hat));
        var updated = ownership.WithEntries(new[] { Entry("1", Hat, status: SponsorInventoryEntryStatus.Suspended) });

        Assert.Multiple(() =>
        {
            Assert.That(updated.Entries.Count, Is.EqualTo(1));
            Assert.That(updated.IsItemAvailable(Hat), Is.False);
            Assert.That(ownership.IsItemAvailable(Hat), Is.True);
        });
    }

    [Test]
    public void CatalogIndexFindsItemsAndKeepsFirstDuplicate()
    {
        var catalog = new SponsorInventoryCatalog(
            "v1",
            new[]
            {
                Item(Hat, SponsorInventoryItemKind.Equipment, "TestHat"),
                Item("test:hat-copy", SponsorInventoryItemKind.Equipment, "TestHat"),
                Item(Hat, SponsorInventoryItemKind.Equipment, "OtherHat"),
                Item(Pet, SponsorInventoryItemKind.Pet, "TestHat"),
            },
            new[]
            {
                new SponsorInventoryPackInfo { Id = "test:pack", ItemIds = new[] { Hat } },
            });

        Assert.Multiple(() =>
        {
            Assert.That(catalog.Items.Select(item => item.Id), Is.EqualTo(new[] { Hat, Pet }));
            Assert.That(catalog.TryGetItem(Hat, out var byId) && byId.Prototype == "TestHat", Is.True);
            Assert.That(catalog.TryGetEquipment("TestHat", out var byPrototype) && byPrototype.Id == Hat, Is.True);
            Assert.That(catalog.TryGetItem(SponsorInventoryItemKind.Pet, "TestHat", out var pet) && pet.Id == Pet, Is.True);
            Assert.That(catalog.TryGetEquipment("OtherHat", out _), Is.False);
            Assert.That(catalog.TryGetItem((string) null, out _), Is.False);
            Assert.That(catalog.TryGetPack("test:pack", out var pack) && pack.ItemIds.Length == 1, Is.True);
            Assert.That(catalog.TryGetPack("test:missing", out _), Is.False);
        });
    }

    private SponsorInventoryOwnership CreateOwnership(params SponsorInventoryEntry[] entries)
    {
        var catalog = new SponsorInventoryCatalog(
            "v1",
            new[]
            {
                Item(Hat, SponsorInventoryItemKind.Equipment, "TestHat"),
                Item(Pet, SponsorInventoryItemKind.Pet, "TestPet"),
                Item(Theme, SponsorInventoryItemKind.GhostTheme, "TestTheme"),
            },
            Array.Empty<SponsorInventoryPackInfo>());

        return new SponsorInventoryOwnership(catalog, entries, () => _clock);
    }

    private static SponsorInventoryItemInfo Item(string id, SponsorInventoryItemKind kind, string prototype)
    {
        return new SponsorInventoryItemInfo
        {
            Id = id,
            Kind = kind,
            Prototype = prototype,
        };
    }

    private static SponsorInventoryEntry Entry(
        string id,
        string itemId,
        SponsorInventoryEntryStatus status = SponsorInventoryEntryStatus.Active,
        SponsorInventoryEntrySource source = SponsorInventoryEntrySource.Purchase,
        SponsorInventoryOwnershipType ownershipType = SponsorInventoryOwnershipType.Permanent,
        DateTime? expiresAt = null)
    {
        return new SponsorInventoryEntry
        {
            Id = id,
            ItemId = itemId,
            Source = source,
            OwnershipType = ownershipType,
            Status = status,
            Scope = SponsorInventoryEntryScope.Projects,
            ExpiresAt = expiresAt,
            GrantedAt = Now.AddDays(-7),
        };
    }
}
