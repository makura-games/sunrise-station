using System;
using Content.Shared._Sunrise.SponsorInventory;
using Content.Sunrise.Interfaces.Shared;
using NUnit.Framework;

namespace Content.Tests.Shared._Sunrise.SponsorInventory;

[TestFixture]
[TestOf(typeof(SponsorInventoryContract))]
public sealed class SponsorInventoryContractTests
{
    [Test]
    public void EnumValuesRoundTripThroughContractStrings()
    {
        Assert.Multiple(() =>
        {
            foreach (var kind in Enum.GetValues<SponsorInventoryItemKind>())
            {
                Assert.That(SponsorInventoryContract.TryParseKind(SponsorInventoryContract.ToContractString(kind), out var parsed), Is.True);
                Assert.That(parsed, Is.EqualTo(kind));
            }

            foreach (var rarity in Enum.GetValues<SponsorInventoryRarity>())
            {
                Assert.That(SponsorInventoryContract.TryParseRarity(SponsorInventoryContract.ToContractString(rarity), out var parsed), Is.True);
                Assert.That(parsed, Is.EqualTo(rarity));
            }

            foreach (var source in Enum.GetValues<SponsorInventoryEntrySource>())
            {
                Assert.That(SponsorInventoryContract.TryParseSource(SponsorInventoryContract.ToContractString(source), out var parsed), Is.True);
                Assert.That(parsed, Is.EqualTo(source));
            }

            foreach (var ownershipType in Enum.GetValues<SponsorInventoryOwnershipType>())
            {
                Assert.That(SponsorInventoryContract.TryParseOwnershipType(SponsorInventoryContract.ToContractString(ownershipType), out var parsed), Is.True);
                Assert.That(parsed, Is.EqualTo(ownershipType));
            }

            foreach (var status in Enum.GetValues<SponsorInventoryEntryStatus>())
            {
                Assert.That(SponsorInventoryContract.TryParseStatus(SponsorInventoryContract.ToContractString(status), out var parsed), Is.True);
                Assert.That(parsed, Is.EqualTo(status));
            }

            foreach (var scope in Enum.GetValues<SponsorInventoryEntryScope>())
            {
                Assert.That(SponsorInventoryContract.TryParseScope(SponsorInventoryContract.ToContractString(scope), out var parsed), Is.True);
                Assert.That(parsed, Is.EqualTo(scope));
            }
        });
    }

    [Test]
    public void ContractStringsAreExact()
    {
        Assert.Multiple(() =>
        {
            Assert.That(SponsorInventoryContract.ToContractString(SponsorInventoryItemKind.GhostTheme), Is.EqualTo("ghostTheme"));
            Assert.That(SponsorInventoryContract.ToContractString(SponsorInventoryEntrySource.BattlePass), Is.EqualTo("battle_pass"));
            Assert.That(SponsorInventoryContract.ToContractString(SponsorInventoryOwnershipType.UntilDate), Is.EqualTo("until_date"));

            // Значения сравниваются точно: другой регистр — это неизвестное значение.
            Assert.That(SponsorInventoryContract.TryParseKind("GhostTheme", out _), Is.False);
            Assert.That(SponsorInventoryContract.TryParseSource("battlePass", out _), Is.False);
            Assert.That(SponsorInventoryContract.TryParseStatus(null, out _), Is.False);
        });
    }

    [Test]
    public void OnlySitePurchaseErrorsHaveContractStrings()
    {
        Assert.Multiple(() =>
        {
            foreach (var error in Enum.GetValues<SponsorInventoryPurchaseError>())
            {
                if (!SponsorInventoryContract.TryGetContractString(error, out var value))
                    continue;

                Assert.That(SponsorInventoryContract.TryParsePurchaseError(value, out var parsed), Is.True);
                Assert.That(parsed, Is.EqualTo(error));
            }

            Assert.That(SponsorInventoryContract.TryGetContractString(SponsorInventoryPurchaseError.None, out _), Is.False);
            Assert.That(SponsorInventoryContract.TryGetContractString(SponsorInventoryPurchaseError.Timeout, out _), Is.False);
            Assert.That(SponsorInventoryContract.TryGetContractString(SponsorInventoryPurchaseError.OutcomeUnknown, out _), Is.False);
            Assert.That(SponsorInventoryContract.TryGetContractString(SponsorInventoryPurchaseError.Busy, out _), Is.False);
            Assert.That(SponsorInventoryContract.TryGetContractString(SponsorInventoryPurchaseError.RateLimited, out _), Is.False);

            Assert.That(SponsorInventoryContract.TryParsePurchaseError("no-such-code", out var unknown), Is.False);
            Assert.That(unknown, Is.EqualTo(SponsorInventoryPurchaseError.Unknown));
        });
    }

    [Test]
    public void EveryPurchaseErrorHasItsOwnMessage()
    {
        Assert.Multiple(() =>
        {
            foreach (var error in Enum.GetValues<SponsorInventoryPurchaseError>())
            {
                if (error == SponsorInventoryPurchaseError.None)
                    continue;

                var message = SunriseInventoryPurchaseErrors.GetMessage(error).ToString();
                Assert.That(message, Does.StartWith("donation-terminal-inventory-purchase-error-"), error.ToString());
            }

            Assert.That(SunriseInventoryPurchaseErrors.IsOutcomeUnknown(SponsorInventoryPurchaseError.OutcomeUnknown), Is.True);
            Assert.That(SunriseInventoryPurchaseErrors.IsOutcomeUnknown(SponsorInventoryPurchaseError.AlreadyOwned), Is.False);

            // Пока исход неизвестен, повторная отправка обязана идти с прежним ключом идемпотентности.
            Assert.That(SunriseInventoryPurchaseErrors.KeepsIdempotencyKey(SponsorInventoryPurchaseError.OutcomeUnknown), Is.True);
            Assert.That(SunriseInventoryPurchaseErrors.KeepsIdempotencyKey(SponsorInventoryPurchaseError.Busy), Is.True);
            Assert.That(SunriseInventoryPurchaseErrors.KeepsIdempotencyKey(SponsorInventoryPurchaseError.InsufficientBalance), Is.False);
        });
    }
}
