#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using Content.Client._Sunrise.Lobby.UI;
using Content.Client._Sunrise.Surveys;
using Content.Client._Sunrise.Surveys.UI;
using Content.Client.Stylesheets;
using Content.Client.UserInterface.Systems.Ghost.Widgets;
using Content.Shared.Mind;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.IntegrationTests.Fixtures;
using Content.Server.GameTicking;
using Content.Shared._Sunrise.Surveys;
using Content.Shared.CCVar;
using Content.Shared.GameTicking;
using Content.Shared.Preferences;
using Content.Shared.Roles;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Prototypes;
using Vars = Content.Shared._Sunrise.SunriseCCVars.SunriseCCVars;
using ServerSurveys = Content.Server._Sunrise.Surveys.SurveySystem;

namespace Content.IntegrationTests.Tests._Sunrise.Surveys;

/// <summary>
/// Проверяет привязку опросов к раунду на настоящем игровом цикле с подставным API опросов.
/// </summary>
[TestFixture]
public sealed class SurveyRoundTest : GameTest
{
    private static readonly ProtoId<JobPrototype> Passenger = "Passenger";
    private static readonly ProtoId<JobPrototype> Engineer = "StationEngineer";
    // Эти правила загружаются только через TestPrototypes и отсутствуют в каталоге игры.
    private static EntProtoId Rule => "SurveyRoundTestRule";
    private static EntProtoId PickedRule => "SurveyRoundTestPickedRule";

    private const string Weights = "SurveyRoundTestWeights";
    // Режим раунда содержит только правило Secret, а оно выбирает второй режим.
    private const string SecretPreset = "SurveyRoundTestSecret";
    private const string PickedPreset = "SurveyRoundTestPicked";

    internal const string Map = "SurveyRoundTestMap";
    private const string General = "00000000-0000-0000-0000-000000000001";
    private const string OtherJob = "00000000-0000-0000-0000-000000000002";
    private const string Department = "00000000-0000-0000-0000-000000000003";
    private const string RoundRule = "00000000-0000-0000-0000-000000000004";
    private const string Job = "00000000-0000-0000-0000-000000000005";
    private const string Mode = "00000000-0000-0000-0000-000000000006";

    [TestPrototypes]
    private static readonly string Prototypes = @$"
- type: gameMap
  id: {Map}
  mapName: {Map}
  mapPath: /Maps/Test/empty.yml
  minPlayers: 0
  stations:
    Empty:
      stationProto: StandardNanotrasenStation
      components:
        - type: StationNameSetup
          mapNameTemplate: ""Empty""
        - type: StationJobs
          availableJobs:
            {Passenger}: [ -1, -1 ]
            {Engineer}: [ -1, -1 ]

- type: entity
  id: {Rule}
  parent: BaseGameRule

- type: entity
  id: {PickedRule}
  parent: BaseGameRule

- type: gamePreset
  id: {SecretPreset}
  name: secret-title
  description: secret-description
  showInVote: false
  rules:
  - Secret

- type: gamePreset
  id: {PickedPreset}
  name: extended-title
  description: extended-description
  showInVote: false
  rules:
  - {PickedRule}

- type: weightedRandom
  id: {Weights}
  weights:
    {PickedPreset}: 1
";

    public override PoolSettings PoolSettings => new()
    {
        DummyTicker = false,
        Connected = true,
        InLobby = true,
        Dirty = true,
    };

    private static SurveyDefinition Bound(string context) => new()
    {
        Id = Guid.NewGuid(),
        Revision = 1,
        Kind = "playtest",
        Title = context,
        Questions = [],
        Contexts = [context],
    };

    private static string Form(string id, int priority, string contexts) =>
        $$"""
        {"schema_version":1,"id":"{{id}}","revision":1,"kind":"playtest","title":"Опрос {{priority}}","priority":{{priority}},
        "contexts":{{contexts}},"questions":[{"key":"used","label":"Пробовали?","type":"bool"}]}
        """;

    [Test]
    public async Task RoundRolesModesAndRulesPutMatchingSurveysFirst()
    {
        var pair = Pair;
        var server = pair.Server;
        var client = pair.Client;
        var catalog = "{\"server_id\":\"alpha\",\"surveys\":[" + string.Join(",",
            Form(General, 100, "[]"),
            Form(OtherJob, 50, """["job:Captain","rule:NoSuchRule","preset:NoSuchPreset"]"""),
            Form(Department, 5, """["department:Engineering"]"""),
            Form(Mode, 3, $$"""["preset:{{PickedPreset}}"]"""),
            Form(RoundRule, 1, $$"""["rule:{{Rule}}"]"""),
            Form(Job, 0, $$"""["job:Mime","job:{{Engineer}}"]""")) + "]}";
        using var api = new FakeSurveyApi(catalog);
        var ticker = server.System<GameTicker>();
        var surveys = server.System<ServerSurveys>();
        var ui = client.ResolveDependency<IUserInterfaceManager>();
        var user = client.User!.Value;
        var received = new List<AvailableSurveysEvent>();
        await SurveyWindowTest.ClearJoinWindows(pair);
        await client.WaitPost(() => client.System<SurveySystem>().CatalogReceived += received.Add);

        // Ответы подставного API приходят вне игрового потока, а сервер ждёт их 15 секунд реального времени.
        // Клиент тестовой сборки возвращается в лобби дольше, поэтому после раунда сначала прокручиваем
        // только сервер: он успевает отправить каталог, и лишь затем клиент обрабатывает накопленное.
        async Task Wait(Func<bool> done, bool serverFirst = false)
        {
            for (var i = 0; serverFirst && i < 40; i++)
            {
                await Task.Delay(25);
                await server.WaitRunTicks(1);
            }

            for (var i = 0; i < 200 && !done(); i++)
            {
                await Task.Delay(50);
                await pair.RunTicksSync(3);
            }

            await server.WaitAssertion(() => Assert.That(done(), Is.True, surveys.GetStatus()));
        }

        static string[] Ids(AvailableSurveysEvent message) => message.Surveys.Select(f => f.Id.ToString()).ToArray();

        // Клиент применяет включение опросов с задержкой игрового состояния, а каталог обрабатывает сразу.
        // Поэтому сначала включаем опросы и только потом даём серверу адрес API.
        await server.WaitPost(() =>
        {
            var cfg = server.CfgMan;
            cfg.SetCVar(CCVars.GameMap, Map);
            cfg.SetCVar(Vars.SurveysAutoOpen, true);
            cfg.SetCVar(Vars.SurveysEnabled, true);
        });
        await pair.RunTicksSync(10);
        await server.WaitPost(() =>
        {
            var cfg = server.CfgMan;
            cfg.SetCVar(Vars.SurveysApiTimeout, 5);
            cfg.SetCVar(Vars.SurveysServerId, "alpha");
            cfg.SetCVar(Vars.SurveysApiToken, "integration-test-token-0123456789");
            cfg.SetCVar(Vars.SurveysApiUrl, api.Url);
        });

        // До раунда игрок получает только счётчик: совпадений нет, порядок задаёт приоритет.
        await Wait(() => received.Count > 0);
        Assert.Multiple(() =>
        {
            Assert.That(received[0].Passive, Is.True);
            Assert.That(received[0].AutoOpen, Is.False);
            Assert.That(received[0].Relevant, Is.Empty);
            Assert.That(Ids(received[0]), Is.EqualTo(new[] { General, OtherJob, Department, Mode, RoundRule, Job }));
            Assert.That(surveys.GetStatus(), Does.Contain("unknown round contexts: rule:NoSuchRule, preset:NoSuchPreset"));
            Assert.That(surveys.GetStatus(), Does.Not.Contain(PickedPreset));
        });
        await client.WaitAssertion(() =>
        {
            var button = ((SunriseLobbyGui) ui.ActiveScreen!).SurveysButton;
            Assert.That(button.HasStyleClass(StyleClass.Negative), Is.True);
            Assert.That(button.Text, Does.Contain("6"));
            Assert.That(ui.WindowRoot.Children.OfType<SurveyWindow>(), Is.Empty);
        });

        // Раунд: режим выбирает правило Secret, игрок выходит инженером, по ходу запускается игровое правило.
        await pair.SetJobPriorities((Passenger, JobPriority.Never), (Engineer, JobPriority.High));
        await server.WaitPost(() =>
        {
            server.CfgMan.SetCVar(CCVars.SecretWeightPrototype, Weights);
            ticker.SetGamePreset(SecretPreset);
        });
        ticker.ToggleReadyAll(true);
        await server.WaitPost(() => ticker.StartRound());
        await pair.RunTicksSync(10);
        await server.WaitPost(() => Assert.That(ticker.StartGameRule(Rule), Is.True));
        await pair.RunTicksSync(5);
        Assert.That(ticker.RunLevel, Is.EqualTo(GameRunLevel.InRound));
        Assert.That(ticker.PlayerGameStatuses[user], Is.EqualTo(PlayerGameStatus.JoinedGame));
        Assert.That(ticker.CurrentPreset?.ID, Is.EqualTo(SecretPreset));
        Assert.That(ticker.IsGameRuleActive(PickedRule), Is.True, "Secret должен был запустить правила выбранного режима");

        // Счётчик появляется раньше приглашения, а возврат в тело отменяет ожидание.
        received.Clear();
        await server.WaitPost(() =>
        {
            server.CfgMan.SetCVar(Vars.SurveysAutoOpen, false);
            var body = server.PlayerMan.SessionsDict[user].AttachedEntity!.Value;
            Assert.That(server.System<SharedMindSystem>().TryGetMind(body, out var mind, out _), Is.True);
            server.System<MobStateSystem>().ChangeMobState(body, MobState.Dead);
            Assert.That(server.System<Content.Server.Ghost.GhostSystem>().OnGhostAttempt(mind, true), Is.True);
        });
        await Wait(() => received.Any(m => m.Passive));
        Assert.That(received.Any(m => m.GhostReminder), Is.False);
        await pair.RunTicksSync(10);
        await client.WaitAssertion(() =>
        {
            var button = ui.GetActiveUIWidgetOrNull<GhostGui>()!.SurveysButton;
            Assert.That(button.Text, Does.Contain("6"));
            Assert.That(button.HasStyleClass(StyleClass.Negative), Is.True);
        });

        // Приглашение получает любой призрак, поэтому дальше персонаж жив.
        await server.WaitPost(() =>
        {
            var session = server.PlayerMan.SessionsDict[user];
            server.System<SharedMindSystem>().UnVisit(session);
            server.System<MobStateSystem>().ChangeMobState(session.AttachedEntity!.Value, MobState.Alive);
            surveys.GhostReminderRepeat = TimeSpan.FromSeconds(5);
        });
        await pair.RunTicksSync(10);
        received.Clear();
        var elapsed = System.Diagnostics.Stopwatch.StartNew();
        await server.WaitPost(() =>
        {
            var body = server.PlayerMan.SessionsDict[user].AttachedEntity!.Value;
            Assert.That(server.System<SharedMindSystem>().TryGetMind(body, out var mind, out _), Is.True);
            Assert.That(server.System<Content.Server.Ghost.GhostSystem>().OnGhostAttempt(mind, true), Is.True);
        });
        await Wait(() => received.Any(m => m.Passive));
        while (elapsed.Elapsed < TimeSpan.FromSeconds(30))
        {
            Assert.That(received.Any(m => m.GhostReminder), Is.False);
            await Task.Delay(250);
            await pair.RunTicksSync(1);
        }
        await Wait(() => received.Any(m => m.GhostReminder));
        Assert.That(received.Count(m => m.GhostReminder), Is.EqualTo(1));

        // Игрок ничего не прошёл: приглашение повторяется после паузы, но только один раз.
        elapsed.Restart();
        await Wait(() => received.Count(m => m.GhostReminder) == 2);
        Assert.That(elapsed.Elapsed, Is.GreaterThan(TimeSpan.FromSeconds(3)));
        elapsed.Restart();
        while (elapsed.Elapsed < TimeSpan.FromSeconds(7))
        {
            await Task.Delay(250);
            await pair.RunTicksSync(1);
        }
        Assert.That(received.Count(m => m.GhostReminder), Is.EqualTo(2));
        await server.WaitPost(() => server.CfgMan.SetCVar(Vars.SurveysAutoOpen, true));

        var opened = ServerSurveys.Conversion.WithLabels("post_round", "opened");
        var started = ServerSurveys.Conversion.WithLabels("post_round", "started");
        var beforeOpen = opened.Value;
        var beforeStart = started.Value;
        await server.WaitPost(() => ticker.EndRound());
        await pair.RunTicksSync(5);
        received.Clear();
        await server.WaitPost(() => ticker.RestartRound());

        // После раунда окно открывается само, а опросы по роли, отделу, режиму и правилу раунда идут первыми.
        await Wait(() => received.Any(m => m.AutoOpen), serverFirst: true);
        await SurveyWindowTest.ClearJoinWindows(pair);
        var offer = received.Last(m => m.AutoOpen);
        Assert.Multiple(() =>
        {
            Assert.That(offer.Result, Is.EqualTo(SurveyResult.Success));
            Assert.That(Ids(offer), Is.EqualTo(new[] { Department, Mode, RoundRule, Job, General, OtherJob }));
            Assert.That(offer.Relevant.Select(id => id.ToString()), Is.EqualTo(new[] { Department, Mode, RoundRule, Job }));
        });
        await server.WaitAssertion(() =>
        {
            var session = server.PlayerMan.SessionsDict[user];
            var forms = offer.Surveys.ToDictionary(f => f.Id.ToString());
            Assert.That(surveys.IsRelevant(session, forms[Job]), Is.True);
            Assert.That(surveys.IsRelevant(session, forms[OtherJob]), Is.False);
            Assert.That(surveys.IsRelevant(session, forms[General]), Is.False);

            // Режим, назначенный на раунд, засчитывается наравне с выбранным правилом Secret.
            Assert.That(surveys.IsRelevant(session, Bound($"preset:{SecretPreset}")), Is.True);
            Assert.That(surveys.IsRelevant(session, Bound($"preset:{PickedPreset}")), Is.True);
            Assert.That(surveys.IsRelevant(session, Bound("preset:Nukeops")), Is.False);
        });
        await pair.RunTicksSync(10);

        // Сразу открыта первая анкета по раунду, но начатой она до ответа не считается.
        SurveyWindow Window() => ui.WindowRoot.Children.OfType<SurveyWindow>().Single();
        await client.WaitAssertion(() => Assert.That(
            Window().FindControl<RichTextLabel>("Heading").GetFormattedMessage()?.ToString(), Is.EqualTo("Опрос 5")));
        Assert.That(started.Value, Is.EqualTo(beforeStart));
        await SurveyWindowTest.ClickControl(pair, () => Window().FindControl<Button>("BackButton"));
        await pair.RunTicksSync(3);
        await client.WaitAssertion(() =>
        {
            var window = Window();
            var body = window.FindControl<BoxContainer>("Body").Children.ToArray();
            Assert.That(body.OfType<PanelContainer>().Count(), Is.EqualTo(6));
            // Группа опросов по раунду и остальные разделены заголовками.
            Assert.That(body[0], Is.TypeOf<RichTextLabel>());
            Assert.That(body[5], Is.TypeOf<RichTextLabel>());
        });

        // Повторное открытие и неизвестные анкеты не должны увеличивать счётчики.
        await client.WaitPost(() =>
        {
            var system = client.System<SurveySystem>();
            system.Track(SurveySource.PostRound);
            system.Track(SurveySource.PostRound, Guid.NewGuid());
            system.Track(SurveySource.PostRound, Guid.Parse(Job));
            system.Track(SurveySource.PostRound, Guid.Parse(Job));
        });
        await pair.RunTicksSync(10);
        Assert.That(opened.Value, Is.EqualTo(beforeOpen + 1));
        Assert.That(started.Value, Is.EqualTo(beforeStart + 1));

        // Перезапуск из лобби без раунда не должен затирать контекст сыгранного раунда.
        received.Clear();
        await server.WaitPost(() => ticker.RestartRound());
        await pair.RunTicksSync(10);
        await server.WaitAssertion(() =>
        {
            var session = server.PlayerMan.SessionsDict[user];
            Assert.That(surveys.IsRelevant(session, offer.Surveys.Single(f => f.Id.ToString() == Job)), Is.True);
        });
    }

    /// <summary>Отвечает каталогом на запрос списка и пустым состоянием игрока на остальные запросы.</summary>
    private sealed class FakeSurveyApi : IDisposable
    {
        private const string State = """{"completed":[],"signed":[],"pending":false,"libraries":{}}""";

        private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
        private readonly CancellationTokenSource _stop = new();
        private readonly string _catalog;

        public string Url { get; }

        public FakeSurveyApi(string catalog)
        {
            _catalog = catalog;
            _listener.Start();
            Url = $"http://127.0.0.1:{((IPEndPoint) _listener.LocalEndpoint).Port}";
            _ = Task.Run(Serve);
        }

        private async Task Serve()
        {
            try
            {
                while (!_stop.IsCancellationRequested)
                {
                    using var connection = await _listener.AcceptTcpClientAsync(_stop.Token);
                    await using var stream = connection.GetStream();
                    var request = await ReadRequest(stream);
                    var body = Encoding.UTF8.GetBytes(request.StartsWith("GET ", StringComparison.Ordinal) &&
                                                      request.Contains("/api/v1/game/surveys/active", StringComparison.Ordinal)
                        ? _catalog
                        : State);
                    var head = Encoding.ASCII.GetBytes("HTTP/1.1 200 OK\r\nContent-Type: application/json\r\n" +
                                                       $"Content-Length: {body.Length}\r\nConnection: close\r\n\r\n");
                    await stream.WriteAsync(head, _stop.Token);
                    await stream.WriteAsync(body, _stop.Token);
                }
            }
            catch (Exception e) when (e is OperationCanceledException or ObjectDisposedException or SocketException
                                          or System.IO.IOException)
            {
                // Остановка теста закрывает сокет посреди ожидания.
            }
        }

        // Читает заголовки и тело по Content-Length, чтобы клиент не получил сброс соединения до ответа.
        private async Task<string> ReadRequest(NetworkStream stream)
        {
            var data = new List<byte>();
            var buffer = new byte[4096];
            var expected = -1;
            while (expected < 0 || data.Count < expected)
            {
                var read = await stream.ReadAsync(buffer, _stop.Token);
                if (read == 0)
                    break;

                data.AddRange(buffer.AsSpan(0, read).ToArray());
                if (expected >= 0)
                    continue;

                var text = Encoding.ASCII.GetString(data.ToArray());
                var end = text.IndexOf("\r\n\r\n", StringComparison.Ordinal);
                if (end < 0)
                    continue;

                var length = text[..end].Split("\r\n")
                    .Where(line => line.StartsWith("Content-Length:", StringComparison.OrdinalIgnoreCase))
                    .Select(line => int.Parse(line["Content-Length:".Length..].Trim()))
                    .FirstOrDefault();
                expected = end + 4 + length;
            }

            return Encoding.ASCII.GetString(data.ToArray());
        }

        public void Dispose()
        {
            _stop.Cancel();
            _listener.Stop();
        }
    }
}
