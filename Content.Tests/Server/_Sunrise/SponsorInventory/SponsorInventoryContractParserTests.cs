using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Content.Server._Sunrise.SponsorInventory;
using Content.Sunrise.Interfaces.Shared;
using NUnit.Framework;

namespace Content.Tests.Server._Sunrise.SponsorInventory;

[TestFixture]
[TestOf(typeof(SponsorInventoryContractParser))]
public sealed class SponsorInventoryContractParserTests
{
    private const string ContractDirectory = "SunrisePrivate/Tools/SponsorInventoryMock/contract";

    [Test]
    public void ParsesReferenceInitialData()
    {
        var warnings = new List<string>();
        var parsed = SponsorInventoryContractParser.TryParseInitialData(
            ReadContractExample("initial-data.json"),
            out var data,
            warnings.Add);

        Assert.That(parsed, Is.True);
        Assert.That(warnings, Is.Empty);

        Assert.Multiple(() =>
        {
            Assert.That(data.CatalogVersion, Is.EqualTo("catalog-v12"));
            Assert.That(data.SponsorTier, Is.EqualTo(2));
            Assert.That(data.Balance, Is.EqualTo(150));
            Assert.That(data.Revision, Is.EqualTo("rev-42"));
            Assert.That(data.Items, Has.Length.EqualTo(8));
            Assert.That(data.Packs, Has.Length.EqualTo(1));
            Assert.That(data.Entries, Has.Length.EqualTo(10));
        });

        var pin = data.Items.Single(item => item.Id == "sunrise_station:pin-rainbow");
        Assert.Multiple(() =>
        {
            Assert.That(pin.Kind, Is.EqualTo(SponsorInventoryItemKind.Equipment));
            Assert.That(pin.Prototype, Is.EqualTo("ClothingNeckLGBTPin"));
            Assert.That(pin.Rarity, Is.EqualTo(SponsorInventoryRarity.Standard));
            Assert.That(pin.Network, Is.False);
            Assert.That(pin.Name, Is.Null);
            Assert.That(pin.Description, Is.Null);
            Assert.That(pin.Purchasable, Is.True);
            Assert.That(pin.Price, Is.EqualTo(5));
            Assert.That(pin.IncludedInTiers, Is.Empty);
            Assert.That(pin.Usage.Jobs, Is.Empty);
        });

        var hardhat = data.Items.Single(item => item.Id == "sunrise_station:hardhat-gold");
        Assert.Multiple(() =>
        {
            Assert.That(hardhat.Rarity, Is.EqualTo(SponsorInventoryRarity.Rare));
            Assert.That(hardhat.Name, Is.Not.Null.And.Not.Empty);
            Assert.That(hardhat.Description, Is.Not.Null.And.Not.Empty);
            Assert.That(hardhat.Usage.Jobs, Is.EqualTo(new[] { "StationEngineer" }));
            Assert.That(hardhat.Usage.Departments, Is.EqualTo(new[] { "Engineering" }));
            Assert.That(hardhat.Usage.ExcludeJobs, Is.EqualTo(new[] { "TechnicalAssistant" }));
            Assert.That(hardhat.IncludedInTiers, Is.EqualTo(new[] { 2, 3 }));
        });

        var networkItem = data.Items.Single(item => item.Id == "plushie-network");
        Assert.Multiple(() =>
        {
            Assert.That(networkItem.Network, Is.True);
            Assert.That(networkItem.Rarity, Is.EqualTo(SponsorInventoryRarity.Mythic));
        });

        Assert.Multiple(() =>
        {
            Assert.That(KindOf(data, "sunrise_station:species-felinid"), Is.EqualTo(SponsorInventoryItemKind.Species));
            Assert.That(KindOf(data, "sunrise_station:marking-felinid-ears"), Is.EqualTo(SponsorInventoryItemKind.Marking));
            Assert.That(KindOf(data, "sunrise_station:voice-felinid"), Is.EqualTo(SponsorInventoryItemKind.Voice));
            Assert.That(KindOf(data, "sunrise_station:ghost-clown"), Is.EqualTo(SponsorInventoryItemKind.GhostTheme));
            Assert.That(KindOf(data, "sunrise_station:pet-rabbit"), Is.EqualTo(SponsorInventoryItemKind.Pet));
            Assert.That(
                data.Items.Single(item => item.Id == "sunrise_station:pet-rabbit").Rarity,
                Is.EqualTo(SponsorInventoryRarity.Legendary));
        });

        var pack = data.Packs[0];
        Assert.Multiple(() =>
        {
            Assert.That(pack.Id, Is.EqualTo("sunrise_station:starter-pack"));
            Assert.That(pack.PreviewItemId, Is.EqualTo("sunrise_station:hardhat-gold"));
            Assert.That(
                pack.ItemIds,
                Is.EqualTo(new[] { "sunrise_station:pin-rainbow", "sunrise_station:hardhat-gold" }));
            Assert.That(pack.Price, Is.EqualTo(40));
        });

        var purchased = data.Entries.Single(entry => entry.Id == "0b6f6a52-3a0e-4c7e-9d0b-0f1f6f6b0001");
        Assert.Multiple(() =>
        {
            Assert.That(purchased.ItemId, Is.EqualTo("sunrise_station:pin-rainbow"));
            Assert.That(purchased.Source, Is.EqualTo(SponsorInventoryEntrySource.Purchase));
            Assert.That(purchased.OwnershipType, Is.EqualTo(SponsorInventoryOwnershipType.Permanent));
            Assert.That(purchased.Status, Is.EqualTo(SponsorInventoryEntryStatus.Active));
            Assert.That(purchased.Scope, Is.EqualTo(SponsorInventoryEntryScope.Projects));
            Assert.That(purchased.ExpiresAt, Is.Null);
            Assert.That(purchased.GrantCode, Is.Null);
            Assert.That(purchased.GrantedAt, Is.EqualTo(new DateTime(2026, 12, 6, 10, 0, 0, DateTimeKind.Utc)));
            Assert.That(purchased.GrantedAt.Kind, Is.EqualTo(DateTimeKind.Utc));
        });

        var network = data.Entries.Single(entry => entry.Id == "0b6f6a52-3a0e-4c7e-9d0b-0f1f6f6b0002");
        Assert.That(network.Scope, Is.EqualTo(SponsorInventoryEntryScope.Network));

        var subscription = data.Entries.Single(entry => entry.Id == "0b6f6a52-3a0e-4c7e-9d0b-0f1f6f6b0003");
        Assert.Multiple(() =>
        {
            Assert.That(subscription.Source, Is.EqualTo(SponsorInventoryEntrySource.Subscription));
            Assert.That(subscription.OwnershipType, Is.EqualTo(SponsorInventoryOwnershipType.Subscription));
            Assert.That(subscription.GrantCode, Is.EqualTo("tier_2"));
        });

        var suspended = data.Entries.Single(entry => entry.Id == "0b6f6a52-3a0e-4c7e-9d0b-0f1f6f6b0004");
        Assert.That(suspended.Status, Is.EqualTo(SponsorInventoryEntryStatus.Suspended));

        var untilDate = data.Entries.Single(entry => entry.Id == "0b6f6a52-3a0e-4c7e-9d0b-0f1f6f6b0005");
        Assert.Multiple(() =>
        {
            Assert.That(untilDate.Source, Is.EqualTo(SponsorInventoryEntrySource.Manual));
            Assert.That(untilDate.OwnershipType, Is.EqualTo(SponsorInventoryOwnershipType.UntilDate));
            Assert.That(untilDate.ExpiresAt, Is.EqualTo(new DateTime(2026, 12, 20, 10, 0, 0, DateTimeKind.Utc)));
        });

        var compensation = data.Entries.Single(entry => entry.Id == "0b6f6a52-3a0e-4c7e-9d0b-0f1f6f6b0006");
        Assert.That(compensation.Source, Is.EqualTo(SponsorInventoryEntrySource.Compensation));
    }

    [Test]
    public void UnknownEnumValuesSkipOnlyTheirElements()
    {
        var warnings = new List<string>();
        var parsed = SponsorInventoryContractParser.TryParseInitialData(
            ReadContractExample("initial-data-unknown-enums.json"),
            out var data,
            warnings.Add);

        Assert.That(parsed, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(data.CatalogVersion, Is.EqualTo("catalog-v13"));
            Assert.That(data.Revision, Is.EqualTo("rev-43"));
            Assert.That(data.Items.Select(item => item.Id), Is.EqualTo(new[] { "sunrise_station:pin-rainbow" }));
            Assert.That(
                data.Entries.Select(entry => entry.Id),
                Is.EqualTo(new[] { "0b6f6a52-3a0e-4c7e-9d0b-0f1f6f6b0101" }));

            // Два предмета и четыре записи с незнакомыми значениями: каждый пропуск попадает в журнал.
            Assert.That(warnings, Has.Count.EqualTo(6));
            Assert.That(warnings.Count(warning => warning.Contains("emote")), Is.EqualTo(1));
            Assert.That(warnings.Count(warning => warning.Contains("ancient")), Is.EqualTo(1));
            Assert.That(warnings.Count(warning => warning.Contains("season_reward")), Is.EqualTo(1));
            Assert.That(warnings.Count(warning => warning.Contains("rental")), Is.EqualTo(1));
            Assert.That(warnings.Count(warning => warning.Contains("frozen")), Is.EqualTo(1));
            Assert.That(warnings.Count(warning => warning.Contains("galaxy")), Is.EqualTo(1));
        });
    }

    [Test]
    public void ParsesReferencePurchaseSuccess()
    {
        var parsed = SponsorInventoryContractParser.TryParsePurchaseResult(
            ReadContractExample("purchase-success.json"),
            out var result);

        Assert.That(parsed, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(result.Success, Is.True);
            Assert.That(result.Error, Is.EqualTo(SponsorInventoryPurchaseError.None));
            Assert.That(result.OperationId, Is.EqualTo("7d2b7f0a-52c8-4a55-9a43-6a3d5c0e0301"));
            Assert.That(result.Balance, Is.EqualTo(110));
            Assert.That(result.Revision, Is.EqualTo("rev-44"));
            Assert.That(result.Entries, Has.Length.EqualTo(1));
        });

        var entry = result.Entries[0];
        Assert.Multiple(() =>
        {
            Assert.That(entry.Id, Is.EqualTo("0b6f6a52-3a0e-4c7e-9d0b-0f1f6f6b0201"));
            Assert.That(entry.ItemId, Is.EqualTo("sunrise_station:hardhat-gold"));
            Assert.That(entry.Source, Is.EqualTo(SponsorInventoryEntrySource.Purchase));
            Assert.That(entry.OwnershipType, Is.EqualTo(SponsorInventoryOwnershipType.Permanent));
        });
    }

    [Test]
    public void ParsesReferencePurchaseError()
    {
        var parsed = SponsorInventoryContractParser.TryParsePurchaseResult(
            ReadContractExample("purchase-error.json"),
            out var result);

        Assert.That(parsed, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(result.Success, Is.False);
            Assert.That(result.Error, Is.EqualTo(SponsorInventoryPurchaseError.AlreadyOwned));
            Assert.That(result.Entries, Is.Empty);
            Assert.That(result.OperationId, Is.Null);
            Assert.That(result.Balance, Is.EqualTo(150));
            Assert.That(result.Revision, Is.EqualTo("rev-42"));
        });
    }

    [Test]
    public void UnknownPurchaseErrorCodeBecomesUnknown()
    {
        var warnings = new List<string>();
        var parsed = SponsorInventoryContractParser.TryParsePurchaseResult(
            "{\"success\": false, \"error\": \"backend-exploded\"}",
            out var result,
            warnings.Add);

        Assert.That(parsed, Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(result.Success, Is.False);
            Assert.That(result.Error, Is.EqualTo(SponsorInventoryPurchaseError.Unknown));
            Assert.That(warnings, Has.Count.EqualTo(1));
        });
    }

    [TestCase("not json")]
    [TestCase("[]")]
    [TestCase("{}")]
    [TestCase("{\"catalogVersion\": \"v1\", \"revision\": \"r1\", \"items\": {}, \"entries\": []}")]
    public void MalformedInitialDataIsRejected(string json)
    {
        Assert.That(SponsorInventoryContractParser.TryParseInitialData(json, out var data), Is.False);
        Assert.That(data, Is.Null);
    }

    [TestCase("not json")]
    [TestCase("{}")]
    [TestCase("{\"success\": \"yes\"}")]
    public void MalformedPurchaseResultIsRejected(string json)
    {
        Assert.That(SponsorInventoryContractParser.TryParsePurchaseResult(json, out var result), Is.False);
        Assert.That(result, Is.Null);
    }

    [Test]
    public void PackWithSkippedItemIsSkipped()
    {
        const string json = """
            {
              "catalogVersion": "v1",
              "revision": "r1",
              "sponsorTier": 0,
              "balance": 0,
              "items": [
                { "id": "known", "kind": "equipment", "prototype": "A", "rarity": "standard" },
                { "id": "unknown", "kind": "emote", "prototype": "B", "rarity": "standard" },
                { "id": "duplicate", "kind": "equipment", "prototype": "A", "rarity": "rare" }
              ],
              "packs": [
                { "id": "good", "itemIds": ["known"], "price": 1 },
                { "id": "bad", "itemIds": ["known", "unknown"], "price": 1 }
              ],
              "entries": []
            }
            """;

        Assert.That(SponsorInventoryContractParser.TryParseInitialData(json, out var data), Is.True);
        Assert.Multiple(() =>
        {
            // Второй предмет с той же парой «вид + прототип» не попадает в каталог.
            Assert.That(data.Items.Select(item => item.Id), Is.EqualTo(new[] { "known" }));
            Assert.That(data.Packs.Select(pack => pack.Id), Is.EqualTo(new[] { "good" }));
        });
    }

    [Test]
    public void ContractExampleIdempotencyKeyIsGuid()
    {
        using var document = System.Text.Json.JsonDocument.Parse(ReadContractExample("purchase-request.json"));
        var key = document.RootElement.GetProperty("idempotencyKey").GetString();

        Assert.That(Guid.TryParse(key, out _), Is.True);
    }

    private static SponsorInventoryItemKind KindOf(SponsorInventoryInitialData data, string itemId)
    {
        return data.Items.Single(item => item.Id == itemId).Kind;
    }

    /// <summary>
    /// Эталонные примеры лежат в приватном репозитории: без него тесты контракта пропускаются.
    /// </summary>
    private static string ReadContractExample(string fileName)
    {
        var directory = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);
        while (directory != null)
        {
            var path = Path.Combine(directory.FullName, ContractDirectory, fileName);
            if (File.Exists(path))
                return File.ReadAllText(path);

            directory = directory.Parent;
        }

        Assert.Ignore($"Contract example {fileName} was not found: the private repository is not checked out.");
        return string.Empty;
    }
}
