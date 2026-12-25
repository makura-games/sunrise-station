#nullable enable
using System.Collections.Generic;
using System;
using System.Linq;
using System.Numerics;
using Content.Client._Sunrise.Lobby.UI;
using Content.Client._Sunrise.Surveys;
using Content.Client._Sunrise.Surveys.UI;
using Content.Client._Sunrise.Tutorial.TutorialWindow;
using Content.Client._Sunrise.UserInterface.Systems.JoinWindowQueue;
using Content.Client.Gameplay;
using Content.Client.Lobby;
using Content.Client.Stylesheets;
using Content.Client.Tips;
using Content.IntegrationTests.Pair;
using Content.Server.GameTicking;
using Content.Shared._Sunrise.SunriseCCVars;
using Content.Shared._Sunrise.Surveys;
using Content.Shared.CCVar;
using Robust.Client.State;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;
using Robust.Shared.Configuration;
using Robust.Shared.Input;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Network;

namespace Content.IntegrationTests.Tests._Sunrise.Surveys;

[TestFixture]
public sealed class SurveyWindowTest
{
    [Test]
    public async Task LobbyButtonVisibilityAndAutoOpenFollowCatalogAndCVar()
    {
        await using var ctx = await CreateSurveyLobbyContext(enableAndOpen: false);
        var ui = ctx.Ui;
        var form = CreateTestForm();
        var catalog = new AvailableSurveysEvent([form], true, SurveyResult.Success);

        await ctx.Pair.Client.WaitAssertion(() =>
        {
            Assert.That(((SunriseLobbyGui) ui.ActiveScreen!).SurveysButton.Visible, Is.False);
            Assert.That(ctx.FindWindow(), Is.Null);
        });

        await ctx.Pair.Server.WaitPost(() => ctx.Pair.Server.ResolveDependency<IConfigurationManager>()
            .SetCVar(SunriseCCVars.SurveysEnabled, true));
        await ctx.Pair.RunTicksSync(10);
        await ctx.SendCatalog(new AvailableSurveysEvent([], true, SurveyResult.Success));

        await ctx.Pair.Client.WaitAssertion(() =>
        {
            var lobby = (SunriseLobbyGui) ui.ActiveScreen!;
            Assert.That(lobby.SurveysButton.Visible, Is.True);
            Assert.That(lobby.SurveysButton.HasStyleClass(StyleClass.Negative), Is.False);
            Assert.That(lobby.SurveysButton.Parent, Is.TypeOf<Content.Client.Info.LinkBanner>());
            Assert.That(ctx.FindWindow(), Is.Null);
        });

        await ctx.SendCatalog(catalog);
        await ctx.Pair.Client.WaitAssertion(() =>
        {
            Assert.That(((SunriseLobbyGui) ui.ActiveScreen!).SurveysButton.HasStyleClass(StyleClass.Negative), Is.True);
            var active = ctx.FindWindow();
            Assert.That(active, Is.Not.Null);
            Assert.That(active!.IsOpen, Is.True);
            Assert.That(HeadingText(active), Is.EqualTo(form.Title));
            Assert.That(GetQuestionRows(active), Is.Not.Empty);
        });

        await ctx.Pair.Client.WaitPost(() => ctx.FindWindow()!.Close());
        await ctx.SendCatalog(catalog);
        await ctx.Pair.Client.WaitAssertion(() => Assert.That(ctx.FindWindow(), Is.Null));

        await ctx.ClickControl(() => ((SunriseLobbyGui) ui.ActiveScreen!).SurveysButton);
        await ctx.Pair.Client.WaitAssertion(() => Assert.That(ctx.FindWindow(), Is.Not.Null));

        await ctx.Pair.Server.WaitPost(() => ctx.Pair.Server.ResolveDependency<IConfigurationManager>()
            .SetCVar(SunriseCCVars.SurveysEnabled, false));
        await ctx.Pair.RunTicksSync(10);
        await ctx.Pair.Client.WaitAssertion(() => Assert.That(ctx.FindWindow(), Is.Null));
    }

    [Test]
    public async Task PassiveCatalogUpdatesCounterWithoutOpeningWindow()
    {
        await using var ctx = await CreateSurveyLobbyContext(enableAndOpen: false);
        var ui = ctx.Ui;
        await ctx.Pair.Server.WaitPost(() => ctx.Pair.Server.ResolveDependency<IConfigurationManager>()
            .SetCVar(SunriseCCVars.SurveysEnabled, true));
        await ctx.Pair.RunTicksSync(10);

        await ctx.SendCatalog(new AvailableSurveysEvent([ctx.Form], false, SurveyResult.Success) { Passive = true });
        await ctx.Pair.Client.WaitAssertion(() =>
        {
            var button = ((SunriseLobbyGui) ui.ActiveScreen!).SurveysButton;
            Assert.That(button.HasStyleClass(StyleClass.Negative), Is.True);
            Assert.That(button.Text, Does.Contain("(1)"));
            Assert.That(ctx.FindWindow(), Is.Null);
        });

        // Открытое окно тихий каталог не перестраивает: игрок может заполнять опрос.
        await ctx.SendCatalog(new AvailableSurveysEvent([ctx.Form], true, SurveyResult.Success));
        await ctx.Pair.Client.WaitAssertion(() => Assert.That(ctx.FindWindow(), Is.Not.Null));
        await ctx.BackToList();
        await ctx.SendCatalog(new AvailableSurveysEvent([], false, SurveyResult.Success) { Passive = true });
        await ctx.Pair.Client.WaitAssertion(() =>
        {
            var button = ((SunriseLobbyGui) ui.ActiveScreen!).SurveysButton;
            Assert.That(button.Text, Does.Contain("(1)"));
            Assert.That(ctx.FindWindow()!.FindControl<BoxContainer>("Body").Children.OfType<PanelContainer>().Count(),
                Is.EqualTo(1));
        });

        // После закрытия окна тот же каталог обновляет счётчик.
        await ctx.Pair.Client.WaitPost(() => ctx.FindWindow()!.Close());
        await ctx.SendCatalog(new AvailableSurveysEvent([], false, SurveyResult.Success) { Passive = true });
        await ctx.Pair.Client.WaitAssertion(() =>
        {
            var button = ((SunriseLobbyGui) ui.ActiveScreen!).SurveysButton;
            Assert.That(button.HasStyleClass(StyleClass.Negative), Is.False);
            Assert.That(ctx.FindWindow(), Is.Null);
        });
    }

    [Test]
    public async Task RoundSurveysFormFirstGroupAndThreeCardsFit()
    {
        await using var ctx = await CreateSurveyLobbyContext(enableAndOpen: false);
        await ctx.Pair.Server.WaitPost(() => ctx.Pair.Server.ResolveDependency<IConfigurationManager>()
            .SetCVar(SunriseCCVars.SurveysEnabled, true));
        await ctx.Pair.RunTicksSync(10);

        // У четвёртой анкеты название длиннее строки: оно должно перенестись, а не вытолкнуть кнопку.
        var forms = Enumerable.Range(1, 4).Select(i => new SurveyDefinition
        {
            Id = Guid.NewGuid(),
            Revision = 1,
            Kind = "playtest",
            Title = i < 4
                ? $"Анкета {i}"
                : "Плейтест: Новое лобби, топ игроков, эмодзи, озвучка в лобби и новые возможности персонализации спонсоров",
            Category = i == 4 ? "Интерфейс" : "Станция и роли",
            ResponsesCount = i == 3 ? 10 : 9,
            Description = "Расскажите, как прошёл раунд на этой должности: что получилось, что мешало и чего не хватило. " +
                          "Это займёт пару минут и поможет нам довести изменения до основной сборки.",
            Questions = [new SurveyQuestion { Key = "used", Type = SurveyQuestionType.Bool, Label = "Пробовали?" }],
        }).ToArray();
        await ctx.SendCatalog(new AvailableSurveysEvent(forms, true, SurveyResult.Success) { Relevant = [forms[0].Id] });
        await ctx.Pair.Client.WaitAssertion(() => Assert.That(HeadingText(ctx.FindWindow()!), Is.EqualTo(forms[0].Title)));
        await ctx.BackToList();
        await ctx.Pair.RunTicksSync(3);

        await ctx.Pair.Client.WaitAssertion(() =>
        {
            var window = ctx.FindWindow()!;
            var scroll = window.FindControl<ScrollContainer>("Scroll");
            var body = window.FindControl<BoxContainer>("Body").Children.ToArray();
            var cards = body.OfType<PanelContainer>().ToArray();
            Assert.That(cards, Has.Length.EqualTo(4));
            // Заголовок группы по раунду, её анкета, заголовок остальных, остальные анкеты.
            Assert.That(body.Select(c => c is RichTextLabel), Is.EqualTo(new[] { true, false, true, false, false, true, false }));
            string Metadata(int index) => cards[index].Children.Single().Children.OfType<BoxContainer>().Single()
                .Children.OfType<BoxContainer>().Single().Children.OfType<RichTextLabel>().Last()
                .GetFormattedMessage()!.ToString();
            Assert.That(Metadata(1), Does.Not.Contain("9"));
            Assert.That(Metadata(2), Does.Contain("10"));
            Assert.That(cards[0].PanelOverride, Is.Not.SameAs(cards[1].PanelOverride));
            foreach (var card in cards)
            {
                var button = card.Children.OfType<BoxContainer>().Single()
                    .Children.OfType<BoxContainer>().Single()
                    .Children.OfType<Button>().Single();
                Assert.That(button.Size.X, Is.GreaterThanOrEqualTo(160));
                Assert.That(button.GlobalPosition.X + button.Size.X,
                    Is.LessThanOrEqualTo(card.GlobalPosition.X + card.Size.X - 8),
                    "кнопка должна оставаться внутри карточки");
            }

            Assert.That(cards[3].Size.Y, Is.GreaterThan(cards[1].Size.Y), "длинное название должно переноситься");
            Assert.That(scroll.Size.Y, Is.GreaterThan(0));
            Assert.That(cards[2].GlobalPosition.Y + cards[2].Size.Y,
                Is.LessThanOrEqualTo(scroll.GlobalPosition.Y + scroll.Size.Y),
                "три анкеты должны быть видны без прокрутки");
        });

        // Без совпадений по раунду остаются только заголовки тем.
        await ctx.Pair.Client.WaitPost(() => ctx.FindWindow()!.Close());
        await ctx.ClickControl(() => ((SunriseLobbyGui) ctx.Ui.ActiveScreen!).SurveysButton);
        await ctx.SendCatalog(new AvailableSurveysEvent(forms, false, SurveyResult.Success));
        await ctx.Pair.Client.WaitAssertion(() =>
        {
            var body = ctx.FindWindow()!.FindControl<BoxContainer>("Body").Children.ToArray();
            Assert.That(body.OfType<RichTextLabel>().Select(label => label.GetFormattedMessage()!.ToString()),
                Is.EqualTo(new[] { "Станция и роли", "Интерфейс" }));
        });
    }

    [Test]
    public async Task AutoOpenedSurveyStartsWithFirstAnswer()
    {
        await using var ctx = await CreateSurveyLobbyContext(enableAndOpen: false);
        await ctx.Pair.Server.WaitPost(() => ctx.Pair.Server.CfgMan.SetCVar(SunriseCCVars.SurveysEnabled, true));
        await ctx.Pair.RunTicksSync(10);
        await ctx.SendCatalog(new AvailableSurveysEvent([ctx.Form], true, SurveyResult.Success));

        var started = new List<Guid>();
        await ctx.Pair.Client.WaitPost(() => ctx.FindWindow()!.FormStarted += started.Add);
        Button Choice(int index) => GetQuestionRows(ctx.FindWindow()!)[0]
            .Children.OfType<BoxContainer>().Single().Children.OfType<Button>().ElementAt(index);
        await ctx.ClickControl(() => Choice(0));
        Assert.That(started, Is.EqualTo(new[] { ctx.Form.Id }));
        await ctx.ClickControl(() => Choice(1));
        Assert.That(started, Has.Count.EqualTo(1));

        // Из списка анкету выбирает сам игрок, поэтому она начата сразу.
        await ctx.BackToList();
        await ctx.OpenSingleCatalogEntry();
        Assert.That(started, Has.Count.EqualTo(2));
    }

    [Test]
    public async Task NextSurveyKeepsDetailAndShowsProgress()
    {
        await using var ctx = await CreateSurveyLobbyContext();
        var next = new SurveyDefinition
        {
            Id = Guid.NewGuid(), Revision = 1, Kind = "playtest", Title = "Вторая анкета",
            Questions = [new SurveyQuestion { Key = "ok", Type = SurveyQuestionType.Bool, Label = "Пробовали?" }],
        };
        var remaining = new SurveyFormState(next);
        await ctx.Pair.Client.WaitPost(() => ctx.FindWindow()!.ShowCatalog(
            [new SurveyFormState(ctx.Form), remaining], SurveyResult.Success));
        await ctx.Pair.RunTicksSync(3);
        await ctx.ClickControl(() => ctx.FindWindow()!.FindControl<BoxContainer>("Body")
            .Children.OfType<PanelContainer>().First().Children.Single().Children.OfType<BoxContainer>().Single()
            .Children.OfType<Button>().Single());
        DefaultWindow detail = null!;
        await ctx.Pair.Client.WaitAssertion(() =>
        {
            var window = ctx.FindWindow()!;
            detail = ctx.Ui.WindowRoot.Children.OfType<DefaultWindow>().Single(w => w.Visible && w.Title == window.Title);
            window.ShowResult(new SurveySubmissionResultEvent(ctx.Form.Id, SurveyResult.Success, []), [remaining]);
            Assert.That(window.FindControl<Label>("SurveyProgress").Text, Does.Contain("1").And.Contain("2"));
            Assert.That(window.FindControl<Button>("NextSurveyButton").Visible, Is.True);
        });
        await ctx.Pair.RunTicksSync(3);
        await ctx.ClickControl(() => ctx.FindWindow()!.FindControl<Button>("NextSurveyButton"));
        await ctx.Pair.Client.WaitAssertion(() =>
        {
            var window = ctx.FindWindow()!;
            Assert.That(detail.IsOpen, Is.True);
            Assert.That(HeadingText(window), Is.EqualTo(next.Title));
            Assert.That(GetQuestionRows(window), Has.Length.EqualTo(1));
            window.ShowResult(new SurveySubmissionResultEvent(next.Id, SurveyResult.Success, []), []);
            Assert.That(window.FindControl<Label>("SurveyProgress").Text, Does.Contain("2").And.Not.Contain("1"));
            Assert.That(window.FindControl<Button>("NextSurveyButton").Visible, Is.False);
        });
    }

    [Test]
    public async Task StartedSurveySurvivesObservingAndReturnToLobby()
    {
        await using var ctx = await CreateSurveyLobbyContext();
        var server = ctx.Pair.Server;
        var client = ctx.Pair.Client;
        var ticker = server.System<GameTicker>();
        var states = client.ResolveDependency<IStateManager>();
        await server.WaitPost(() => server.CfgMan.SetCVar(CCVars.GameMap, SurveyRoundTest.Map));

        await ctx.OpenSingleCatalogEntry();
        Button NoButton() => GetQuestionRows(ctx.FindWindow()!)[0]
            .Children.OfType<BoxContainer>().Single().Children.OfType<Button>().Last();
        var submissions = 0;
        await client.WaitPost(() => ctx.FindWindow()!.Submitted += _ => submissions++);
        await ctx.ClickControl(NoButton);
        await ctx.ClickControl(() => ctx.FindWindow()!.FindControl<Button>("BackButton"));
        await ctx.OpenSingleCatalogEntry();
        SurveyWindow window = null!;
        await client.WaitAssertion(() =>
        {
            window = ctx.FindWindow()!;
            Assert.That(NoButton().Pressed, Is.True);
            Assert.That(window.FindControl<RichTextLabel>("DraftHint").Visible, Is.True);
            Assert.That(window.FindControl<Button>("SubmitButton").Disabled, Is.False);
        });

        void AssertStarted<T>()
        {
            Assert.That(states.CurrentState, Is.TypeOf<T>());
            Assert.That(ctx.FindWindow(), Is.SameAs(window));
            Assert.That(window.IsOpen, Is.True);
            Assert.That(GetQuestionRows(window), Is.Not.Empty);
        }

        // Раунд начинается без игрока, затем он уходит в наблюдатели: окно с начатым опросом остаётся.
        await server.WaitPost(() => ticker.StartRound());
        await ctx.Pair.RunTicksSync(10);
        await server.WaitPost(() => ticker.JoinAsObserver(server.PlayerMan.Sessions.Single()));
        await ctx.Pair.RunTicksSync(30);
        await client.WaitAssertion(AssertStarted<GameplayState>);

        // Конец раунда возвращает призрака в лобби. Игра закрывает при этом свои окна, но не начатый опрос.
        await server.WaitPost(() => ticker.RestartRound());
        await ctx.Pair.RunTicksSync(30);
        await client.WaitAssertion(AssertStarted<LobbyState>);

        // Живому персонажу опросы недоступны: при выходе в раунд окно закрывается.
        await server.WaitPost(() =>
        {
            ticker.ToggleReadyAll(true);
            ticker.StartRound();
        });
        await ctx.Pair.RunTicksSync(30);
        await client.WaitAssertion(() =>
        {
            Assert.That(states.CurrentState, Is.TypeOf<GameplayState>());
            Assert.That(client.AttachedEntity, Is.Not.Null);
            Assert.That(window.IsOpen, Is.False);
            Assert.That(ctx.FindWindow(), Is.Null);
            Assert.That(submissions, Is.Zero);
        });

        await server.WaitPost(() => ticker.RestartRound());
        await ctx.Pair.RunTicksSync(30);
        await ClearJoinWindows(ctx.Pair);
        // Начатая анкета открывается вместе с черновиком.
        await ctx.SendCatalog(new AvailableSurveysEvent([ctx.Form], true, SurveyResult.Success));
        await client.WaitAssertion(() => Assert.That(NoButton().Pressed, Is.True));
    }

    [Test]
    public async Task DraftRestoresPageAndAnswersOnlyForSameRevision()
    {
        await using var ctx = await CreateSurveyLobbyContext(enableAndOpen: false);
        var client = ctx.Pair.Client;
        await ctx.Pair.Server.WaitPost(() => ctx.Pair.Server.CfgMan.SetCVar(SunriseCCVars.SurveysEnabled, true));
        await ctx.Pair.RunTicksSync(10);

        SurveyDefinition Form(int revision) => new()
        {
            Id = ctx.Form.Id,
            Title = ctx.Form.Title,
            Kind = "playtest",
            Revision = revision,
            Questions =
            [
                ctx.Form.Questions[0],
                new SurveyQuestion { Key = "extra", Type = SurveyQuestionType.Bool, Label = "Ещё?", Page = 2 },
            ],
        };

        async Task Reopen(int revision)
        {
            await client.WaitPost(() => ctx.FindWindow()!.Close());
            await ctx.ClickControl(() => ((SunriseLobbyGui) ctx.Ui.ActiveScreen!).SurveysButton);
            await ctx.SendCatalog(new AvailableSurveysEvent([Form(revision)], false, SurveyResult.Success));
            await ctx.OpenSingleCatalogEntry();
        }

        Button Yes(int row) => GetQuestionRows(ctx.FindWindow()!)[row]
            .Children.OfType<BoxContainer>().Single().Children.OfType<Button>().First();

        await ctx.SendCatalog(new AvailableSurveysEvent([Form(1)], true, SurveyResult.Success));
        await ctx.ClickControl(() => Yes(0));
        await ctx.ClickControl(() => ctx.FindWindow()!.FindControl<Button>("NextButton"));
        await ctx.ClickControl(() => Yes(1));
        await Reopen(1);
        await client.WaitAssertion(() =>
        {
            Assert.That(GetQuestionRows(ctx.FindWindow()!)[1].Visible, Is.True);
            Assert.That(Yes(0).Pressed && Yes(1).Pressed, Is.True);
        });

        await Reopen(2);
        await client.WaitAssertion(() =>
        {
            Assert.That(GetQuestionRows(ctx.FindWindow()!)[0].Visible, Is.True);
            Assert.That(Yes(0).Pressed || Yes(1).Pressed, Is.False);
        });
    }

    [Test]
    public async Task GhostReminderOpensSurveysOnClick()
    {
        await using var ctx = await CreateSurveyLobbyContext(enableAndOpen: false);
        var server = ctx.Pair.Server;
        var ticker = server.System<GameTicker>();
        await server.WaitPost(() =>
        {
            server.CfgMan.SetCVar(CCVars.GameMap, SurveyRoundTest.Map);
            server.CfgMan.SetCVar(SunriseCCVars.SurveysEnabled, true);
            ticker.StartRound();
        });
        await ctx.Pair.RunTicksSync(10);
        await server.WaitPost(() => ticker.JoinAsObserver(server.PlayerMan.Sessions.Single()));
        await ctx.Pair.RunTicksSync(30);
        await ctx.SendCatalog(new AvailableSurveysEvent([ctx.Form], false, SurveyResult.Success)
            { Passive = true, GhostReminder = true });
        TippyUI tippy = null!;
        await ctx.Pair.Client.WaitAssertion(() =>
        {
            tippy = ctx.Ui.ActiveScreen!.GetOrAddWidget<TippyUI>();
            Assert.That(tippy.Visible, Is.True);
            Assert.That(ctx.FindWindow(), Is.Null);
        });
        await ctx.ClickControl(() => tippy);
        await ctx.Pair.Client.WaitAssertion(() =>
        {
            Assert.That(ctx.FindWindow(), Is.Not.Null);
            Assert.That(tippy.MouseFilter, Is.EqualTo(Control.MouseFilterMode.Ignore));
        });
    }

    [Test]
    public async Task OfferReceivedByGhostBeforeLobbyOpensInLobby()
    {
        await using var ctx = await CreateSurveyLobbyContext(enableAndOpen: false);
        var server = ctx.Pair.Server;
        var client = ctx.Pair.Client;
        var ticker = server.System<GameTicker>();
        var states = client.ResolveDependency<IStateManager>();
        await server.WaitPost(() =>
        {
            server.CfgMan.SetCVar(CCVars.GameMap, SurveyRoundTest.Map);
            server.CfgMan.SetCVar(SunriseCCVars.SurveysEnabled, true);
        });
        await ctx.Pair.RunTicksSync(10);

        await server.WaitPost(() => ticker.StartRound());
        await ctx.Pair.RunTicksSync(10);
        await server.WaitPost(() => ticker.JoinAsObserver(server.PlayerMan.Sessions.Single()));
        await ctx.Pair.RunTicksSync(30);

        // Сервер отправляет предложение сразу после конца раунда, и оно может обогнать возврат клиента в лобби.
        await ctx.SendCatalog(new AvailableSurveysEvent([ctx.Form], true, SurveyResult.Success));
        await client.WaitAssertion(() =>
        {
            Assert.That(states.CurrentState, Is.TypeOf<GameplayState>());
            Assert.That(ctx.FindWindow(), Is.Null);
        });

        await server.WaitPost(() => ticker.RestartRound());
        await ctx.Pair.RunTicksSync(30);
        await ClearJoinWindows(ctx.Pair);
        await client.WaitAssertion(() =>
        {
            Assert.That(states.CurrentState, Is.TypeOf<LobbyState>());
            var window = ctx.FindWindow();
            Assert.That(window, Is.Not.Null);
            Assert.That(HeadingText(window!), Is.EqualTo(ctx.Form.Title));
        });
    }

    [Test]
    public async Task RefreshCooldownUpdatesButtonTextWithoutChangingWidth()
    {
        await using var ctx = await CreateSurveyLobbyContext();
        string? caption = null;
        int width = 0;

        await ctx.Pair.Client.WaitPost(() =>
        {
            var refresh = ctx.FindWindow()!.FindControl<Button>("RetryButton");
            caption = refresh.Text;
            width = refresh.PixelSize.X;
            ctx.FindWindow()!.SetRefreshCooldown(RequestSurveysEvent.RefreshDelay);
        });
        await ctx.Pair.RunTicksSync(2);
        await ctx.Pair.Client.WaitAssertion(() =>
        {
            var refresh = ctx.FindWindow()!.FindControl<Button>("RetryButton");
            Assert.That(refresh.Disabled, Is.True);
            Assert.That(refresh.Text, Does.Match(@"2[.,]0"));
        });

        await ctx.Pair.Client.WaitPost(() => ctx.FindWindow()!.SetRefreshCooldown(TimeSpan.FromMilliseconds(1850)));
        await ctx.Pair.Client.WaitAssertion(() =>
        {
            var refresh = ctx.FindWindow()!.FindControl<Button>("RetryButton");
            Assert.That(refresh.Text, Does.Match(@"1[.,]9"));
            Assert.That(refresh.PixelSize.X, Is.EqualTo(width));
        });

        await ctx.Pair.Client.WaitPost(() => ctx.FindWindow()!.SetRefreshCooldown(TimeSpan.FromMilliseconds(50)));
        await ctx.Pair.Client.WaitAssertion(() =>
        {
            var refresh = ctx.FindWindow()!.FindControl<Button>("RetryButton");
            Assert.That(refresh.Text, Does.Match(@"0[.,]1"));
            Assert.That(refresh.Disabled, Is.True);
        });

        await ctx.Pair.Client.WaitPost(() => ctx.FindWindow()!.SetRefreshCooldown(TimeSpan.Zero));
        await ctx.Pair.Client.WaitAssertion(() =>
        {
            var refresh = ctx.FindWindow()!.FindControl<Button>("RetryButton");
            Assert.That(refresh.Text, Is.EqualTo(caption));
            Assert.That(refresh.Disabled, Is.False);
        });
    }

    [Test]
    public async Task QuestionVisibilityAndScaleWrappingFollowAnswers()
    {
        await using var ctx = await CreateSurveyLobbyContext();
        await ctx.OpenSingleCatalogEntry();

        await ctx.Pair.Client.WaitAssertion(() =>
        {
            var active = ctx.FindWindow()!;
            Assert.That(active.FindControl<Button>("SubmitButton").Visible, Is.True);
            Assert.That(active.FindControl<Button>("BackButton").Visible, Is.True);
            Assert.That(active.FindControl<TabContainer>("Navigation").TabsVisible, Is.False);
            var rows = GetQuestionRows(active);
            Assert.That(rows, Has.Length.EqualTo(5));
            foreach (var row in rows.Skip(3))
            {
                var choices = row.Children.OfType<BoxContainer>().Single().Children.OfType<CheckBox>().ToArray();
                Assert.That(choices, Has.Length.EqualTo(2));
                Assert.That(choices.All(choice => choice.Label.PixelSize.X > 0), Is.True);
            }

            Assert.That(rows[1].Visible, Is.False);
        });

        await ctx.ClickControl(() => GetQuestionRows(ctx.FindWindow()!)[0]
            .Children.OfType<BoxContainer>().Single().Children.OfType<Button>().First());
        await ctx.Pair.Client.WaitPost(() =>
        {
            // Узкая область воспроизводит обрезание длинных подписей в горизонтальной шкале.
            var scale = GetQuestionRows(ctx.FindWindow()!)[1];
            scale.Measure(new Vector2(420, float.PositiveInfinity));
            scale.Arrange(UIBox2.FromDimensions(Vector2.Zero, new Vector2(420, scale.DesiredSize.Y)));
        });
        await ctx.Pair.Client.WaitAssertion(() =>
        {
            var scale = GetQuestionRows(ctx.FindWindow()!)[1];
            Assert.That(scale.Visible, Is.True);
            var options = scale.Children.OfType<Container>().Single().Children.OfType<Button>().ToArray();
            Assert.That(options.Select(option => option.Position.Y).Distinct().Count(), Is.GreaterThan(1));
            foreach (var option in options)
            {
                Assert.That(option.Label.Size.X, Is.GreaterThanOrEqualTo(option.Label.DesiredSize.X));
                Assert.That(option.Position.X + option.Size.X, Is.LessThanOrEqualTo(420));
            }
        });
        await ctx.Pair.RunTicksSync(1);

        await ctx.ClickControl(() => GetQuestionRows(ctx.FindWindow()!)[1]
            .Children.OfType<Container>().Single().Children.OfType<Button>().Last());
        await ctx.Pair.Client.WaitAssertion(() => Assert.That(
            GetQuestionRows(ctx.FindWindow()!)[2].Children.OfType<PanelContainer>().Single()
                .Children.OfType<TextEdit>().Single().Editable,
            Is.True));

        await ctx.ClickControl(() => GetQuestionRows(ctx.FindWindow()!)[0]
            .Children.OfType<BoxContainer>().Single().Children.OfType<Button>().Last());
        await ctx.Pair.Client.WaitAssertion(() =>
        {
            var rows = GetQuestionRows(ctx.FindWindow()!);
            Assert.That(rows[1].Visible, Is.False);
            Assert.That(rows[2].Children.OfType<PanelContainer>().Single()
                .Children.OfType<TextEdit>().Single().Editable, Is.False);
        });
    }

    [Test]
    public async Task SubmitRetryAndSuccessUpdateLobbyButtonAndSections()
    {
        await using var ctx = await CreateSurveyLobbyContext();
        await ctx.OpenSingleCatalogEntry();

        await ctx.ClickControl(() => GetQuestionRows(ctx.FindWindow()!)[0]
            .Children.OfType<BoxContainer>().Single().Children.OfType<Button>().Last());
        await ctx.Pair.Client.WaitAssertion(() => Assert.That(
            ctx.FindWindow()!.FindControl<Button>("SubmitButton").Disabled,
            Is.False));

        await ctx.ClickControl(() => ctx.FindWindow()!.FindControl<Button>("SubmitButton"));
        await ctx.Pair.Client.WaitAssertion(() => Assert.That(
            ctx.FindWindow()!.FindControl<Button>("SubmitButton").Disabled,
            Is.True));

        await ctx.Pair.Server.WaitPost(() => ctx.Network.ServerSendToAll(new MsgSurveySubmission
            { Data = new SurveySubmissionResultEvent(ctx.Form.Id, SurveyResult.Unavailable, []) }));
        await ctx.Pair.RunTicksSync(5);
        await ctx.Pair.Client.WaitAssertion(() =>
        {
            Assert.That(ctx.FindWindow()!.FindControl<Button>("SubmitButton").Disabled, Is.False);
            var yesNo = GetQuestionRows(ctx.FindWindow()!)[0]
                .Children.OfType<BoxContainer>().Single().Children.OfType<Button>().ToArray();
            Assert.That(yesNo[1].Pressed, Is.True);
        });

        await ctx.ClickControl(() => ctx.FindWindow()!.FindControl<Button>("SubmitButton"));
        await ctx.Pair.Server.WaitPost(() => ctx.Network.ServerSendToAll(new MsgSurveySubmission
            { Data = new SurveySubmissionResultEvent(ctx.Form.Id, SurveyResult.Success, []) }));
        await ctx.Pair.RunTicksSync(5);
        await ctx.Pair.Client.WaitAssertion(() =>
        {
            var active = ctx.FindWindow()!;
            var surveysButton = ((SunriseLobbyGui) ctx.Ui.ActiveScreen!).SurveysButton;
            var catalogBody = active.FindControl<BoxContainer>("Body");
            Assert.That(surveysButton.HasStyleClass(StyleClass.Negative), Is.False);
            Assert.That(active.FindControl<Button>("SubmitButton").Visible, Is.False);
            Assert.That(active.Visible, Is.False);
            Assert.That(HeadingText(active), Is.Not.EqualTo(ctx.Form.Title));
            Assert.That(catalogBody.Children.OfType<PanelContainer>().Single().Children.Single(),
                Is.TypeOf<RichTextLabel>());
        });

        await ctx.ClickControl(() => ctx.FindWindow()!.FindControl<Button>("BackButton"));
        await ctx.Pair.Client.WaitAssertion(() =>
        {
            var active = ctx.FindWindow()!;
            Assert.That(active.Visible, Is.True);
            Assert.That(active.FindControl<BoxContainer>("Sections").Children.OfType<Button>()
                .Count(button => button.Size.Y >= 46), Is.EqualTo(4));
        });
    }

    [Test]
    public async Task CatalogSeparatesSectionsAndRemembersActiveTab()
    {
        await using var ctx = await CreateSurveyLobbyContext();
        await ctx.Pair.Client.WaitPost(() =>
        {
            var window = ctx.FindWindow()!;
            var state = new SurveyFormState(ctx.Form);
            var community = new SurveyFormState(new SurveyDefinition
            {
                Id = Guid.NewGuid(),
                Kind = "community",
                Title = "Выбор сообщества",
                Questions = [ctx.Form.Questions[0]],
                Revision = 1,
            });
            window.ShowCatalog([state, community], SurveyResult.Success);
        });
        await ctx.Pair.RunTicksSync(3);

        await ctx.Pair.Client.WaitAssertion(() => Assert.That(
            ctx.FindWindow()!.FindControl<BoxContainer>("Body").Children.OfType<PanelContainer>().Count(),
            Is.EqualTo(1)));

        await ctx.Pair.Client.WaitPost(() => ctx.FindWindow()!.FindControl<TabContainer>("Navigation").CurrentTab = 1);
        await ctx.Pair.RunTicksSync(3);

        await ctx.ClickControl(() => VoteCard(ctx.FindWindow()!).Children.OfType<SurveyQuestionControl>().Single()
            .Children.OfType<BoxContainer>().Single().Children.OfType<Button>().First());
        await ctx.Pair.Client.WaitAssertion(() =>
        {
            var active = ctx.FindWindow()!;
            Assert.That(active.Visible, Is.True);
            Assert.That(active.FindControl<Button>("BackButton").Visible, Is.False);
            Assert.That(active.FindControl<TabContainer>("Navigation").CurrentTab, Is.EqualTo(1));
            Assert.That(VoteButton(active).Disabled, Is.False);
            active.FindControl<TabContainer>("Navigation").CurrentTab = 0;
            active.FindControl<TabContainer>("Navigation").CurrentTab = 1;
            Assert.That(VoteButton(active).Disabled, Is.False);
        });
    }

    private static BoxContainer VoteCard(SurveyWindow window) =>
        window.FindControl<BoxContainer>("Body").Children.OfType<PanelContainer>().First()
            .Children.OfType<BoxContainer>().Single();

    private static Button VoteButton(SurveyWindow window) =>
        VoteCard(window).Children.Last().Children.OfType<Button>().Single();

    [Test]
    public async Task InlineVoteAllowsMultipleChoicesForOneQuestion()
    {
        await using var ctx = await CreateSurveyLobbyContext();
        var poll = new SurveyFormState(new SurveyDefinition
        {
            Id = Guid.NewGuid(), Revision = 1, Kind = "community", Title = "Карты",
            Questions =
            [
                new SurveyQuestion
                {
                    Key = "maps", Label = "Какие две карты обновить?", Required = true,
                    Type = SurveyQuestionType.MultiChoice, MinSelections = 2, MaxSelections = 2,
                    Options = Enumerable.Range(1, 3)
                        .Select(n => new SurveyOption { Key = $"map{n}", Label = $"Карта {n}" }).ToArray(),
                },
            ],
        });
        SurveyWindow window = null!;
        Button[] maps = [];
        await ctx.Pair.Client.WaitAssertion(() =>
        {
            window = ctx.FindWindow()!;
            window.ShowCatalog([poll], SurveyResult.Success);
            maps = VoteCard(window).Children.OfType<SurveyQuestionControl>().Single()
                .Children.OfType<BoxContainer>().Single().Children.OfType<Button>().ToArray();
        });
        await ctx.Pair.RunTicksSync(3);
        await ctx.ClickControl(() => maps[0]);
        await ctx.Pair.Client.WaitAssertion(() =>
        {
            Assert.That(VoteButton(window).Disabled, Is.True);
        });
        await ctx.ClickControl(() => maps[1]);
        await ctx.Pair.Client.WaitAssertion(() =>
        {
            Assert.That(maps[2].Disabled, Is.True);
            Assert.That(VoteButton(window).Disabled, Is.False);
        });
        await ctx.Pair.Client.WaitAssertion(() =>
            Assert.That(poll.Answers().Single().Values, Is.EquivalentTo(new[] { "map1", "map2" })));
    }

    [Test]
    public async Task InlineVoteKeepsSelectionOnFailureAndConfirmsInPlace()
    {
        await using var ctx = await CreateSurveyLobbyContext(enableAndOpen: false);
        var poll = new SurveyDefinition
        {
            Id = Guid.NewGuid(),
            Kind = "community",
            Title = "Обновим карты!",
            Revision = 1,
            Questions = [new SurveyQuestion
            {
                Key = "map",
                Type = SurveyQuestionType.SingleChoice,
                Label = "Какую карту обновить? 🛠️",
                Required = true,
                Options = Enumerable.Range(1, 6)
                    .Select(n => new SurveyOption { Key = $"map{n}", Label = $"Карта {n}" }).ToArray(),
            }],
        };
        await ctx.Pair.Server.WaitPost(() => ctx.Pair.Server.CfgMan.SetCVar(SunriseCCVars.SurveysEnabled, true));
        await ctx.Pair.RunTicksSync(10);
        await ctx.SendCatalog(new AvailableSurveysEvent([poll, ctx.Form], true, SurveyResult.Success));
        var client = ctx.Pair.Client;
        SurveyWindow window = null!;
        Button[] choices = [];
        SubmitSurveyEvent? sent = null;
        var starts = 0;
        await client.WaitAssertion(() =>
        {
            window = ctx.FindWindow()!;
            window.Submitted += msg => sent = msg;
            window.FormStarted += _ => starts++;
            Assert.That(VoteButton(window).Disabled, Is.True);
            choices = VoteCard(window).Children.OfType<SurveyQuestionControl>().Single()
                .Children.OfType<GridContainer>().Single().Children.OfType<Button>().ToArray();
            Assert.That(choices, Has.Length.EqualTo(6));
            var question = VoteCard(window).Children.OfType<SurveyQuestionControl>().Single();
            var label = question.Children.OfType<RichTextLabel>().First().GetFormattedMessage();
            Assert.That(label?.ToString(), Is.EqualTo("Какую карту обновить? 🛠"));
            Assert.That(choices[1].GlobalPosition.X, Is.GreaterThan(choices[0].GlobalPosition.X));
        });
        await ctx.ClickControl(() => choices[0]);
        await ctx.ClickControl(() => choices[1]);
        await client.WaitAssertion(() =>
        {
            Assert.That(starts, Is.EqualTo(1));
            Assert.That(sent, Is.Null);
            Assert.That(choices[0].Pressed, Is.False);
            Assert.That(choices[0].HasStyleClass(StyleClass.Positive), Is.False);
            Assert.That(choices[1].HasStyleClass(StyleClass.Positive), Is.True);
            Assert.That(choices[1].Pressed, Is.True);
            Assert.That(VoteButton(window).Disabled, Is.False);
        });
        await ctx.ClickControl(() => VoteButton(window));
        await client.WaitAssertion(() =>
        {
            Assert.That(sent!.SurveyId, Is.EqualTo(poll.Id));
            Assert.That(sent.Answers.Single().Values, Is.EqualTo(new[] { "map2" }));
            Assert.That(VoteButton(window).Disabled, Is.True);
            Assert.That(choices[1].Disabled, Is.True);
            Assert.That(window.FindControl<Button>("RetryButton").Disabled, Is.True);
        });

        async Task Reply(SurveyResult result)
        {
            await ctx.Pair.Server.WaitPost(() => ctx.Network.ServerSendToAll(new MsgSurveySubmission
                { Data = new SurveySubmissionResultEvent(poll.Id, result, []) }));
            await ctx.Pair.RunTicksSync(5);
        }

        await Reply(SurveyResult.Unavailable);
        await client.WaitAssertion(() =>
        {
            Assert.That(choices[1].Pressed, Is.True);
            Assert.That(VoteButton(window).Disabled, Is.False);
        });
        await ctx.ClickControl(() => VoteButton(window));
        await Reply(SurveyResult.Success);
        await client.WaitAssertion(() =>
        {
            Assert.That(window.Visible, Is.True);
            Assert.That(window.FindControl<TabContainer>("Navigation").CurrentTab, Is.EqualTo(1));
            Assert.That(window.FindControl<Button>("RetryButton").Disabled, Is.False);
            Assert.That(VoteCard(window).Children.OfType<SurveyQuestionControl>(), Is.Empty);
            Assert.That(VoteCard(window).Children.OfType<RichTextLabel>(), Has.Exactly(2).Items);
            var tabs = window.FindControl<BoxContainer>("Sections").Children.OfType<Button>().ToArray();
            Assert.That(tabs[0].Text, Does.Contain("(1)"));
            Assert.That(tabs[1].Text, Does.Contain("(0)"));
        });
    }

    private async Task<SurveyLobbyContext> CreateSurveyLobbyContext(bool enableAndOpen = true)
    {
        var pair = await PoolManager.GetServerClient(new PoolSettings
        {
            InLobby = true,
            Dirty = true,
        });
        await ClearJoinWindows(pair);
        var form = CreateTestForm();
        var ctx = new SurveyLobbyContext(pair, form);
        if (enableAndOpen)
        {
            await ctx.Pair.Server.WaitPost(() => ctx.Pair.Server.ResolveDependency<IConfigurationManager>()
                .SetCVar(SunriseCCVars.SurveysEnabled, true));
            await ctx.Pair.RunTicksSync(10);
            await ctx.SendCatalog(new AvailableSurveysEvent([form], true, SurveyResult.Success));
            await ctx.BackToList();
            await ctx.Pair.RunTicksSync(3);
        }

        return ctx;
    }

    /// <summary>
    /// Освобождает очередь стартовых окон для окна опросов.
    /// </summary>
    /// <remarks>
    /// Клиент в тестах каждый раз считается новым игроком: приглашение в обучение и справочник новичка
    /// встают в очередь раньше опросов и держат её, пока их не закроют. Окно опросов метод не трогает.
    /// </remarks>
    internal static async Task ClearJoinWindows(TestPair pair)
    {
        var quiet = 0;
        for (var i = 0; i < 20 && quiet < 2; i++)
        {
            var closed = false;
            await pair.Client.WaitPost(() =>
            {
                var ui = pair.Client.ResolveDependency<IUserInterfaceManager>();
                var queue = ui.GetUIController<JoinWindowQueueUIController>();
                pair.Client.CfgMan.SetCVar(SunriseCCVars.TutorialPromptSeen, true);
                closed |= queue.Cancel("sunrise-tutorial-prompt");
                closed |= queue.Cancel("sunrise-new-player-guidebook");
                foreach (var prompt in ui.WindowRoot.Children.OfType<TutorialPromptPopup>().ToArray())
                {
                    prompt.Orphan();
                    closed = true;
                }

                // Открытая анкета живёт в отдельном окне с тем же заголовком: её закрытие вернуло бы список.
                var surveys = ui.WindowRoot.Children.OfType<SurveyWindow>().SingleOrDefault()?.Title;
                foreach (var window in ui.WindowRoot.Children.OfType<BaseWindow>()
                             .Where(w => w is not SurveyWindow && (surveys == null || (w as DefaultWindow)?.Title != surveys))
                             .ToArray())
                {
                    window.Close();
                    closed = true;
                }
            });
            await pair.RunTicksSync(5);
            quiet = closed ? 0 : quiet + 1;
        }
    }

    // Заголовок страницы размечен цветом и размером шрифта, тестам нужен только его текст.
    private static string? HeadingText(SurveyWindow active) =>
        active.FindControl<RichTextLabel>("Heading").GetFormattedMessage()?.ToString();

    private static SurveyQuestionControl[] GetQuestionRows(SurveyWindow active)
    {
        return active.FindControl<BoxContainer>("Body").Children.OfType<PanelContainer>()
            .SelectMany(panel => panel.Children)
            .OfType<SurveyQuestionControl>()
            .ToArray();
    }

    private static SurveyDefinition CreateTestForm() => new()
    {
        Id = Guid.NewGuid(),
        Title = "Плейтест: Заводной культ (Ратвар) — оценка баланса и впечатлений от раунда",
        Kind = "playtest",
        Revision = 1,
        Questions =
        [
            new SurveyQuestion { Key = "used", Type = SurveyQuestionType.Bool, Required = true, Label = "Пробовали?" },
            new SurveyQuestion
            {
                Key = "rating",
                Label = "Оценка",
                Type = SurveyQuestionType.Scale,
                Required = true,
                VisibleIf = new SurveyCondition { Question = "used", Operator = SurveyOperator.Eq, Value = "true" },
                Options =
                [
                    new SurveyOption { Key = "ok", Label = "Полностью не заметен" },
                    new SurveyOption { Key = "mixed", Label = "Относительно скрытный" },
                    new SurveyOption { Key = "bad", Label = "Раскрывается с первых минут" },
                ],
            },
            new SurveyQuestion
            {
                Key = "note",
                Label = "Почему?",
                Type = SurveyQuestionType.Text,
                MaxLength = 100,
                EnabledIf = new SurveyCondition { Question = "rating", Operator = SurveyOperator.Eq, Value = "bad" },
            },
            new SurveyQuestion
            {
                Key = "mode",
                Label = "Режим",
                Type = SurveyQuestionType.SingleChoice,
                Options = [new SurveyOption { Key = "a", Label = "А" }, new SurveyOption { Key = "b", Label = "Б" }],
            },
            new SurveyQuestion
            {
                Key = "issues",
                Label = "Проблемы",
                Type = SurveyQuestionType.MultiChoice,
                MaxSelections = 2,
                Options = [new SurveyOption { Key = "speed", Label = "Скорость" }, new SurveyOption { Key = "other", Label = "Другое" }],
            },
        ],
    };

    internal static async Task ClickControl(TestPair pair, Func<Control> getButton)
    {
        Control button = null!;
        ScreenCoordinates point = default;
        Vector2 relativePos = default;
        Vector2 relativePixelPos = default;
        await pair.Client.WaitPost(() =>
        {
            button = getButton();
            point = new ScreenCoordinates(button.GlobalPixelPosition + button.PixelSize / 2, button.Window?.Id ?? default);
            relativePos = point.Position / button.UIScale - button.GlobalPosition;
            relativePixelPos = point.Position - button.GlobalPixelPosition;
        });
        foreach (var direction in new[] { BoundKeyState.Down, BoundKeyState.Up })
        {
            await pair.Client.DoGuiEvent(button, new GUIBoundKeyEventArgs(
                EngineKeyFunctions.UIClick,
                direction,
                point,
                false,
                relativePos,
                relativePixelPos));
            await pair.RunTicksSync(1);
        }
    }

    private sealed class SurveyLobbyContext : IAsyncDisposable
    {
        public readonly TestPair Pair;
        public readonly IUserInterfaceManager Ui;
        public readonly IServerNetManager Network;
        public readonly SurveyDefinition Form;
        private readonly bool _oldEnabled;

        public SurveyLobbyContext(TestPair pair, SurveyDefinition form)
        {
            Pair = pair;
            Ui = Pair.Client.ResolveDependency<IUserInterfaceManager>();
            Network = Pair.Server.ResolveDependency<IServerNetManager>();
            Form = form;
            _oldEnabled = Pair.Server.ResolveDependency<IConfigurationManager>().GetCVar(SunriseCCVars.SurveysEnabled);
        }

        public SurveyWindow? FindWindow() => Ui.WindowRoot.Children.OfType<SurveyWindow>().SingleOrDefault();

        public async Task SendCatalog(AvailableSurveysEvent catalog)
        {
            await Pair.Server.WaitPost(() => Network.ServerSendToAll(new MsgSurveyCatalog { Data = catalog }));
            await Pair.RunTicksSync(10);
        }

        public async Task OpenSingleCatalogEntry()
        {
            await ClickControl(() => FindWindow()!.FindControl<BoxContainer>("Body")
                .Children.OfType<PanelContainer>().Single()
                .Children.OfType<BoxContainer>().Single()
                .Children.OfType<BoxContainer>().Single()
                .Children.OfType<Button>().Single());
        }

        // Предложение после раунда открывает первую анкету. Список доступен по кнопке «К списку».
        public Task BackToList() => ClickControl(() => FindWindow()!.FindControl<Button>("BackButton"));

        public Task ClickControl(Func<Control> getButton) => SurveyWindowTest.ClickControl(Pair, getButton);

        public async ValueTask DisposeAsync()
        {
            try
            {
                await Pair.Client.WaitPost(() => FindWindow()?.Close());
                await Pair.Server.WaitPost(() => Pair.Server.ResolveDependency<IConfigurationManager>()
                    .SetCVar(SunriseCCVars.SurveysEnabled, _oldEnabled));
                await Pair.RunTicksSync(5);
            }
            finally
            {
                await Pair.CleanReturnAsync();
            }
        }
    }
}
