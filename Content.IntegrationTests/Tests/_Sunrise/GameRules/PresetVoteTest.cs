using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server.GameTicking;
using Content.Server.Voting.Managers;
using Content.Shared._Sunrise.SunriseCCVars;
using Content.Shared.CCVar;
using Content.Shared.GameTicking;
using Content.Shared.Voting;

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

    [TestCase(true)]
    [TestCase(false)]
    [RunOnSide(Side.Server)]
    public void AlternativePoolResolvesInOneVote(bool castVote)
    {
        var cfg = Server.CfgMan;
        var votes = Server.ResolveDependency<IVoteManager>();
        var ticker = Server.System<GameTicker>();
        var oldTimer = cfg.GetCVar(CCVars.VoteTimerPreset);
        var oldPool = cfg.GetCVar(SunriseCCVars.GamePresetPool);
        var oldLimits = cfg.GetCVar(SunriseCCVars.IgnorePresetPlayerLimits);
        try
        {
            ticker.SetGamePreset("StorytellerCalm");
            cfg.SetCVar(CCVars.VoteTimerPreset, 0);
            cfg.SetCVar(SunriseCCVars.GamePresetPool, "DefaultHighPopPresetPool");
            cfg.SetCVar(SunriseCCVars.IgnorePresetPlayerLimits, true);
            votes.CreateStandardVote(null, StandardVoteType.Preset);
            var vote = votes.ActiveVotes.Single();
            Assert.That(vote.VotesPerOption.Keys, Is.EquivalentTo(new[] { "Greenshift", "Secret" }));
            if (castVote)
                vote.CastVote(ServerSession!, 0);

            votes.Update();
            Assert.That(votes.ActiveVotes, Is.Empty);
            Assert.That(ticker.Preset?.ID, Is.AnyOf("Greenshift", "Secret"));
            if (castVote)
                Assert.That(ticker.Preset?.ID, Is.EqualTo(vote.VotesPerOption.Keys.First()));
        }
        finally
        {
            cfg.SetCVar(CCVars.VoteTimerPreset, oldTimer);
            cfg.SetCVar(SunriseCCVars.GamePresetPool, oldPool);
            cfg.SetCVar(SunriseCCVars.IgnorePresetPlayerLimits, oldLimits);
        }
    }

    [Test]
    public async Task SinglePresetStartsWithoutVoteAndIsRemembered()
    {
        var ticker = Server.System<GameTicker>();
        var votes = Server.ResolveDependency<IVoteManager>();
        var cfg = Server.CfgMan;
        var oldGridFill = cfg.GetCVar(CCVars.GridFill);
        try
        {
            cfg.SetCVar(CCVars.GridFill, true);
            await Server.WaitAssertion(() =>
            {
                ticker.SetGamePreset("Secret");
                votes.CreateStandardVote(null, StandardVoteType.Preset);
                Assert.That(votes.ActiveVotes, Is.Empty);
                Assert.That(ticker.Preset?.ID, Is.EqualTo("StorytellerCalm"));
            });

            await Pair.WaitClientCommand("toggleready True");
            await Pair.WaitCommand("startround");
            await Pair.RunTicksSync(10);

            Assert.That(ticker.RunLevel, Is.EqualTo(GameRunLevel.InRound));
            Assert.That(ticker.CurrentPreset?.ID, Is.EqualTo("StorytellerCalm"));
            Assert.That(ticker.LastPresetId, Is.EqualTo("StorytellerCalm"));
        }
        finally
        {
            cfg.SetCVar(CCVars.GridFill, oldGridFill);
        }
    }
}
