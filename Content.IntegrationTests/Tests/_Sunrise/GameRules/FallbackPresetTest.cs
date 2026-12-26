#nullable enable
using Content.IntegrationTests.Fixtures;
using Content.Server.GameTicking;
using Content.Server.GameTicking.Presets;
using Content.Shared.CCVar;
using Content.Shared.GameTicking;

namespace Content.IntegrationTests.Tests._Sunrise.GameRules;

/// <summary>
/// Проверяет, что запасной режим запускается, если выбранному режиму не хватило игроков или командования.
/// </summary>
[TestFixture]
public sealed class FallbackPresetTest : GameTest
{
    [TestPrototypes]
    private const string Prototypes = @"
- type: gamePreset
  id: SunriseTestPresetTooFewPlayers
  name: Test Preset
  description: """"
  showInVote: false
  rules:
  - SunriseTestRuleTooFewPlayers

- type: gamePreset
  id: SunriseTestPresetNoCommand
  name: Test Preset
  description: """"
  showInVote: false
  rules:
  - SunriseTestRuleNoCommand

- type: gamePreset
  id: SunriseTestPresetFallback
  name: Test Preset
  description: """"
  showInVote: false
  rules:
  - SunriseTestRuleFallback

- type: entity
  id: SunriseTestRuleTooFewPlayers
  parent: BaseGameRule
  categories: [ GameRules ]
  components:
  - type: GameRule
    minPlayers: 10

- type: entity
  id: SunriseTestRuleNoCommand
  parent: BaseGameRule
  categories: [ GameRules ]
  components:
  - type: GameRule
    minPlayers: 0
    minCommandStaff: 1
  - type: MaxTimeRestartRule
    roundMaxTime: 300
    roundEndDelay: 10

- type: entity
  id: SunriseTestRuleFallback
  parent: BaseGameRule
  categories: [ GameRules ]
  components:
  - type: GameRule
    minPlayers: 0
";

    public override PoolSettings PoolSettings => new()
    {
        Dirty = true,
        DummyTicker = false,
        Connected = true,
        InLobby = true,
    };

    [TestCase("SunriseTestPresetTooFewPlayers")]
    [TestCase("SunriseTestPresetNoCommand")]
    public async Task FallbackStartsAfterFailedPreset(string preset)
    {
        var cfg = Server.CfgMan;
        var ticker = Server.System<GameTicker>();
        var oldFallback = cfg.GetCVar(CCVars.GameLobbyFallbackPreset);
        var oldGridFill = cfg.GetCVar(CCVars.GridFill);

        cfg.SetCVar(CCVars.GridFill, true);
        cfg.SetCVar(CCVars.GameLobbyFallbackPreset, "SunriseTestPresetFallback");
        Assert.That(cfg.GetCVar(CCVars.GameLobbyFallbackEnabled), Is.True);
        Assert.That(ticker.RunLevel, Is.EqualTo(GameRunLevel.PreRoundLobby));

        await Pair.WaitClientCommand("toggleready True");
        await Pair.WaitCommand($"setgamepreset {preset} 9999");
        await Pair.WaitCommand("startround");
        await Pair.RunTicksSync(10);

        Assert.That(ticker.RunLevel, Is.EqualTo(GameRunLevel.InRound));
        Assert.That(ticker.CurrentPreset?.ID, Is.EqualTo("SunriseTestPresetFallback"));

        ticker.SetGamePreset((GamePresetPrototype?) null);
        cfg.SetCVar(CCVars.GameLobbyFallbackPreset, oldFallback);
        cfg.SetCVar(CCVars.GridFill, oldGridFill);
    }
}
