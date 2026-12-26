using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server.GameTicking;
using Content.Shared._Sunrise.SunriseCCVars;

namespace Content.IntegrationTests.Tests._Sunrise.GameRules;

[TestFixture]
public sealed class PresetVoteTest : GameTest
{
    public override PoolSettings PoolSettings => new()
    {
        Dirty = true,
        DummyTicker = false,
        InLobby = true,
    };

    [Test]
    [RunOnSide(Side.Server)]
    public void StorytellerPoolRespectsPopulationAndRotation()
    {
        const string calm = "StorytellerCalm";
        const string classic = "StorytellerClassic";
        const string insane = "StorytellerInsane";
        var ticker = Server.System<GameTicker>();
        Assert.That(Server.CfgMan.GetCVar(SunriseCCVars.GamePresetPool), Is.EqualTo("StorytellerPresetPool"));
        ticker.ClearExcludedPresets();

        Assert.That(ticker.GetPresetVoteOptions(24, calm, false).Keys, Is.EquivalentTo(new[] { calm }));
        Assert.That(ticker.GetPresetVoteOptions(25, calm, false).Keys, Is.EquivalentTo(new[] { classic }));
        Assert.That(ticker.GetPresetVoteOptions(79, null, false).Keys, Is.EquivalentTo(new[] { calm, classic }));
        Assert.That(ticker.GetPresetVoteOptions(80, calm, false).Keys, Is.EquivalentTo(new[] { classic, insane }));
        Assert.That(ticker.GetPresetVoteOptions(80, classic, false).Keys, Is.EquivalentTo(new[] { calm }));

        ticker.AddExcludedPreset(calm);
        Assert.That(ticker.GetPresetVoteOptions(80, insane, false).Keys, Is.EquivalentTo(new[] { calm }));
        Assert.That(ticker.ExcludedPresets, Does.Contain(calm));
        Assert.That(ticker.GetPresetVoteOptions(80, insane, true).Keys, Is.EquivalentTo(new[] { calm }));
        Assert.That(ticker.ExcludedPresets, Is.Empty);
    }
}
