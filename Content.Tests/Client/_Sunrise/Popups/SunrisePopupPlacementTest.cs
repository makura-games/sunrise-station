using System.Numerics;
using Content.Client._Sunrise.Popups;
using NUnit.Framework;
using Robust.Shared.Maths;

namespace Content.Tests.Client._Sunrise.Popups;

[TestFixture]
public sealed class SunrisePopupPlacementTest
{
    [Test]
    public void NarrowNumberStaysAboveDisplacedText()
    {
        var placement = new SunrisePopupPlacement();
        var screen = new UIBox2(0, 0, 500, 300);
        var anchor = new Vector2(260, 200);
        placement.Reserve(new UIBox2(100, 145, 210, 192));
        Assert.That(placement.TryPlace(anchor, screen, new Vector2(160, 30), 10, 1, out var text), Is.True);
        Assert.That(placement.TryPlace(anchor, screen, new Vector2(42, 20), 10, 1, out var number, numeric: true), Is.True);
        Assert.That(number.Bottom, Is.LessThan(text.Top));
    }
}
