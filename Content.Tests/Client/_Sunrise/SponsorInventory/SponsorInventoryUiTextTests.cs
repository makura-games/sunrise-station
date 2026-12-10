using Content.Client._Sunrise.SponsorInventory;
using Content.Sunrise.Interfaces.Shared;
using NUnit.Framework;

namespace Content.Tests.Client._Sunrise.SponsorInventory;

[TestFixture]
[TestOf(typeof(SponsorInventoryUiText))]
public sealed class SponsorInventoryUiTextTests
{
    private static readonly SponsorPlaytimeProgress Progress = new(2, 5);

    [Test]
    public void EntrySuspendedBySiteWaitsForRenewal()
    {
        Assert.Multiple(() =>
        {
            Assert.That(
                SponsorInventoryUiText.GetSuspendedTextKey(false, null),
                Is.EqualTo(SponsorInventoryUiText.SuspendedKey));

            // Требование времени действует, но эту запись приостановил сайт: ей нужно продление подписки.
            Assert.That(
                SponsorInventoryUiText.GetSuspendedTextKey(false, Progress),
                Is.EqualTo(SponsorInventoryUiText.SuspendedKey));
        });
    }

    [Test]
    public void EntryClosedByPlaytimeNamesPlaytime()
    {
        Assert.Multiple(() =>
        {
            Assert.That(
                SponsorInventoryUiText.GetSuspendedTextKey(true, Progress),
                Is.EqualTo(SponsorInventoryUiText.SuspendedPlaytimeHoursKey));

            // Без чисел от сервера текст остаётся про наигранное время, но без часов.
            Assert.That(
                SponsorInventoryUiText.GetSuspendedTextKey(true, null),
                Is.EqualTo(SponsorInventoryUiText.SuspendedPlaytimeKey));
        });
    }

    [TestCase("плащ капитана", "Плащ капитана")]
    [TestCase("Плащ", "Плащ")]
    [TestCase("ian", "Ian")]
    [TestCase("«Космос»", "«Космос»")]
    [TestCase("", "")]
    public void NameStartsWithCapitalLetter(string name, string expected)
    {
        Assert.That(SponsorInventoryUiText.CapitalizeName(name), Is.EqualTo(expected));
    }
}
