using Content.Server._Sunrise.SponsorInventory;
using Content.Shared._Sunrise.SponsorInventory;
using NUnit.Framework;

namespace Content.Tests.Server._Sunrise.SponsorInventory;

[TestFixture]
[TestOf(typeof(SunriseInventoryProfileJson))]
public sealed class SunriseInventoryProfileJsonTests
{
    [Test]
    public void ProfileRoundTrips()
    {
        var profile = new SunriseInventoryProfile();
        profile.Global.SlotItems["neck"] = "test:pin";
        profile.Global.BagItems.Add("test:plushie");
        profile.Jobs["StationEngineer"] = new SunriseInventorySelection
        {
            SlotItems = { ["head"] = "test:hardhat" },
        };

        var json = SunriseInventoryProfileJson.Serialize(profile);

        Assert.That(SunriseInventoryProfileJson.TryDeserialize(json, out var restored), Is.True);
        Assert.That(restored, Is.EqualTo(profile));
    }

    [Test]
    public void StoredShapeIsReadable()
    {
        // Строка в том виде, в каком раскладки уже лежат в базе данных.
        const string json =
            "{\"global\":{\"slotItems\":{\"neck\":\"test:pin\"},\"bagItems\":[\"test:plushie\"]}," +
            "\"jobs\":{\"StationEngineer\":{\"slotItems\":{\"head\":\"test:hardhat\"},\"bagItems\":[]}}}";

        Assert.That(SunriseInventoryProfileJson.TryDeserialize(json, out var profile), Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(profile.Global.SlotItems["neck"], Is.EqualTo("test:pin"));
            Assert.That(profile.Global.BagItems, Is.EqualTo(new[] { "test:plushie" }));
            Assert.That(profile.Jobs["StationEngineer"].SlotItems["head"], Is.EqualTo("test:hardhat"));
        });

        Assert.That(SunriseInventoryProfileJson.Serialize(profile), Is.EqualTo(json));
    }

    [Test]
    public void MissingPartsBecomeEmptySelections()
    {
        Assert.That(SunriseInventoryProfileJson.TryDeserialize("{\"global\":null,\"jobs\":{\"Passenger\":null}}", out var profile), Is.True);
        Assert.Multiple(() =>
        {
            Assert.That(profile.Global.IsEmpty(), Is.True);
            Assert.That(profile.IsEmpty(), Is.True);
        });
    }

    [TestCase("")]
    [TestCase("null")]
    [TestCase("[]")]
    [TestCase("{\"global\":")]
    public void MalformedJsonIsRejected(string json)
    {
        Assert.That(SunriseInventoryProfileJson.TryDeserialize(json, out _), Is.False);
    }
}
