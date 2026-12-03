using System.Collections.Generic;
using Content.Shared._Sunrise.Xenobiology.Orders;
using NUnit.Framework;

namespace Content.Tests.Shared.Xenobiology;

[TestFixture]
public sealed class SlimeOrderManifestTests
{
    [Test]
    public void ManifestRequiresExactPrototypeCounts()
    {
        var manifest = new List<SlimeOrderManifestEntry>
        {
            new("SunriseSlimeExtractGray", 2),
            new("SunriseSlimeExtractBlue", 1),
        };

        Assert.That(SlimeOrderManifest.MatchesExactly(manifest,
            ["SunriseSlimeExtractGray", "SunriseSlimeExtractGray", "SunriseSlimeExtractBlue"]), Is.True);
        Assert.That(SlimeOrderManifest.MatchesExactly(manifest,
            ["SunriseSlimeExtractGray", "SunriseSlimeExtractBlue", "SunriseSlimeExtractOrange"]), Is.False);
        Assert.That(SlimeOrderManifest.MatchesExactly(manifest,
            ["SunriseSlimeExtractGray", "SunriseSlimeExtractGray"]), Is.False);
        Assert.That(SlimeOrderManifest.MatchesExactly(manifest,
            ["SunriseSlimeExtractGray", "SunriseSlimeExtractGray", "SunriseSlimeExtractBlue", "SunriseSlimeExtractBlue"]), Is.False);
    }
}
