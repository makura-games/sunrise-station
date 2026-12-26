using System.Numerics;
using Content.Client._Sunrise.Graphics;
using NUnit.Framework;
using Robust.Shared.Maths;

namespace Content.Tests.Client._Sunrise.Graphics;

[TestFixture, TestOf(typeof(CellMask))]
public sealed class CellMaskTest
{
    private static CellMask CreateMask()
    {
        var mask = new CellMask();
        mask.Reset(new Vector2i(100, 60), 10);
        return mask;
    }

    private static Box2 Box(float x, float y, float width, float height)
    {
        return Box2.FromDimensions(new Vector2(x, y), new Vector2(width, height));
    }

    [Test]
    public void FindsOnlyMarkedCells()
    {
        var mask = CreateMask();
        mask.Mark(Box(22, 31, 6, 6));

        Assert.That(mask.Intersects(Box(25, 35, 1, 1)), Is.True);
        Assert.That(mask.Intersects(Box(5, 5, 20, 30)), Is.True);
        Assert.That(mask.Intersects(Box(41, 31, 6, 6)), Is.False);
        Assert.That(mask.Intersects(Box(22, 11, 6, 6)), Is.False);
    }

    [Test]
    public void ClipsBoxesOutsideTarget()
    {
        var mask = CreateMask();
        mask.Mark(Box(-500, -500, 10, 10));
        mask.Mark(Box(500, 500, 10, 10));
        Assert.That(mask.Intersects(Box(0, 0, 100, 60)), Is.False);

        mask.Mark(Box(-50, 20, 55, 5));
        Assert.That(mask.Intersects(Box(0, 20, 5, 5)), Is.True);
        Assert.That(mask.Intersects(Box(-50, 20, 40, 5)), Is.False);
    }

    [TestCase(100, 60)]
    [TestCase(30, 200)]
    [TestCase(400, 300)]
    public void ResetClearsMarks(int width, int height)
    {
        var mask = CreateMask();
        mask.Mark(Box(0, 0, 100, 60));
        mask.Reset(new Vector2i(width, height), 10);

        Assert.That(mask.Intersects(Box(0, 0, width, height)), Is.False);
        mask.Mark(Box(width - 1, height - 1, 1, 1));
        Assert.That(mask.Intersects(Box(width - 1, height - 1, 1, 1)), Is.True);
    }
}
