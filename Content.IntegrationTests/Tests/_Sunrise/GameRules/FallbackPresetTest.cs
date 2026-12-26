#nullable enable
using System.Collections.Generic;
using Content.IntegrationTests.Fixtures;
using Content.Server.GameTicking;
using Content.Server.GameTicking.Presets;
using Content.Shared.CCVar;
using Content.Shared.GameTicking;
using Content.Shared.GameTicking.Components;
using Content.Server._Sunrise.AssaultOps;
using Content.Server.GameTicking.Rules.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Map.Components;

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
    [TestCase("Nukeops")]
    [TestCase("Xenoborgs")]
    [TestCase("AssaultOps")]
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

        // От сорванного режима не должно остаться ни правил, ни карт, ни строк в итогах раунда.
        await Server.WaitAssertion(() =>
        {
            var textEv = new RoundEndTextAppendEvent();
            Server.EntMan.EventBus.RaiseEvent(EventSource.Local, textEv);

            var gridNames = new List<string>();
            var grids = Server.EntMan.EntityQueryEnumerator<MapGridComponent, MetaDataComponent>();
            while (grids.MoveNext(out _, out var meta))
            {
                gridNames.Add(meta.EntityName);
            }

            Assert.Multiple(() =>
            {
                Assert.That(Server.EntMan.Count<EndedGameRuleComponent>(), Is.Zero, "Остались завершённые правила");
                Assert.That(Server.EntMan.Count<NukeOpsShuttleComponent>(), Is.Zero, "Осталась карта ядерных оперативников");
                Assert.That(gridNames, Does.Not.Contain("mothership"), "Остался материнский корабль");
                Assert.That(Server.EntMan.Count<AssaultOpsShuttleComponent>(), Is.Zero, "Остался шаттл штурмовиков");
                Assert.That(textEv.Text, Does.Not.Contain(Loc.GetString("xenoborgs-crewmajor")));
                Assert.That(textEv.Text, Does.Not.Contain(Loc.GetString("nukeops-neutral")));
            });
        });

        ticker.SetGamePreset((GamePresetPrototype?) null);
        cfg.SetCVar(CCVars.GameLobbyFallbackPreset, oldFallback);
        cfg.SetCVar(CCVars.GridFill, oldGridFill);
    }
}
