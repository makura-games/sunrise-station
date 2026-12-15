#nullable enable
using System;
using System.Linq;
using System.Numerics;
using Content.Client._Sunrise.Lobby.UI;
using Content.Client._Sunrise.Surveys;
using Content.Client._Sunrise.Surveys.UI;
using Content.Client.Stylesheets;
using Content.Shared._Sunrise.SunriseCCVars;
using Content.Shared._Sunrise.Surveys;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Configuration;
using Robust.Shared.Network;
using Robust.Shared.Input;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._Sunrise.Surveys;

[TestFixture]
[NonParallelizable]
public sealed class SurveyWindowTest
{
    [Test]
    public async Task LobbyOpensOnceAndClearsInactiveAnswers()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings
        {
            InLobby = true,
            Fresh = true,
            Destructive = true,
        });
        var client = pair.Client;
        var ui = client.ResolveDependency<IUserInterfaceManager>();
        var server = pair.Server;
        var network = server.ResolveDependency<IServerNetManager>();
        var form = new SurveyDefinition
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

        async Task Click(Control button)
        {
            var point = new ScreenCoordinates(button.GlobalPixelPosition + button.PixelSize / 2, button.Window?.Id ?? default);
            foreach (var direction in new[] { BoundKeyState.Down, BoundKeyState.Up })
            {
                await client.DoGuiEvent(button, new GUIBoundKeyEventArgs(EngineKeyFunctions.UIClick, direction, point,
                    false, point.Position / button.UIScale - button.GlobalPosition, point.Position - button.GlobalPixelPosition));
                await pair.RunTicksSync(1);
            }
        }

        SurveyWindow? Window() => ui.WindowRoot.Children.OfType<SurveyWindow>().SingleOrDefault();
        await client.WaitAssertion(() =>
        {
            Assert.That(((SunriseLobbyGui) ui.ActiveScreen!).SurveysButton.Visible, Is.False);
            Assert.That(Window(), Is.Null);
        });
        await server.WaitPost(() => server.ResolveDependency<IConfigurationManager>().SetCVar(SunriseCCVars.SurveysEnabled, true));
        await pair.RunTicksSync(10);
        await server.WaitPost(() => network.ServerSendToAll(new MsgSurveyCatalog
            { Data = new AvailableSurveysEvent([], true, SurveyResult.Success) }));
        await pair.RunTicksSync(5);
        await client.WaitAssertion(() =>
        {
            var lobby = (SunriseLobbyGui) ui.ActiveScreen!;
            Assert.That(lobby.SurveysButton.Visible, Is.True);
            Assert.That(lobby.SurveysButton.HasStyleClass(StyleClass.Negative), Is.False);
            Assert.That(lobby.SurveysButton.Parent, Is.TypeOf<Content.Client.Info.LinkBanner>());
            Assert.That(Window(), Is.Null);
        });

        var catalog = new AvailableSurveysEvent([form], true, SurveyResult.Success);
        await server.WaitPost(() => network.ServerSendToAll(new MsgSurveyCatalog { Data = catalog }));
        await pair.RunTicksSync(10);
        var surveysButton = ((SunriseLobbyGui) ui.ActiveScreen!).SurveysButton;
        Assert.That(surveysButton.HasStyleClass(StyleClass.Negative), Is.True);
        var active = Window()!;
        Assert.That(active, Is.Not.Null);
        var catalogBody = active.FindControl<BoxContainer>("Body");
        Assert.That(active.Visible, Is.True);
        Assert.That(active.FindControl<Button>("SubmitButton").Visible, Is.False);
        var refresh = active.FindControl<Button>("RetryButton");
        var caption = refresh.Text;
        var width = refresh.PixelSize.X;
        await client.WaitPost(() => active.SetRefreshCooldown(RequestSurveysEvent.RefreshDelay));
        await pair.RunTicksSync(2);
        Assert.That(refresh.Disabled, Is.True);
        Assert.That(refresh.Text, Does.Match(@"2[.,]0"));
        await client.WaitPost(() => active.SetRefreshCooldown(TimeSpan.FromMilliseconds(1850)));
        Assert.That(refresh.Text, Does.Match(@"1[.,]9"));
        Assert.That(refresh.PixelSize.X, Is.EqualTo(width));
        await client.WaitPost(() => active.SetRefreshCooldown(TimeSpan.FromMilliseconds(50)));
        Assert.That(refresh.Text, Does.Match(@"0[.,]1"));
        Assert.That(refresh.Disabled, Is.True);
        await client.WaitPost(() => active.SetRefreshCooldown(TimeSpan.Zero));
        Assert.That(refresh.Text, Is.EqualTo(caption));
        Assert.That(refresh.Disabled, Is.False);
        var entry = catalogBody.Children.OfType<PanelContainer>().Single();
        await Click(entry.Children.OfType<BoxContainer>().Single().Children.OfType<BoxContainer>().Single()
            .Children.OfType<Button>().Single());
        Assert.That(active.FindControl<Button>("SubmitButton").Visible, Is.True);
        Assert.That(active.FindControl<Button>("BackButton").Visible, Is.True);
        Assert.That(active.FindControl<TabContainer>("Navigation").TabsVisible, Is.False);
        var rows = catalogBody.Children.OfType<PanelContainer>().SelectMany(panel => panel.Children)
            .OfType<SurveyQuestionControl>().ToArray();
        Assert.That(rows, Has.Length.EqualTo(5));
        foreach (var row in rows.Skip(3))
        {
            var choices = row.Children.OfType<BoxContainer>().Single().Children.OfType<CheckBox>().ToArray();
            Assert.That(choices, Has.Length.EqualTo(2));
            Assert.That(choices.All(choice => choice.Label.PixelSize.X > 0), Is.True);
        }
        Assert.That(rows[1].Visible, Is.False);
        var yesNo = rows[0].Children.OfType<BoxContainer>().Single().Children.OfType<Button>().ToArray();
        await Click(yesNo[0]);
        Assert.That(rows[1].Visible, Is.True);
        await client.WaitAssertion(() =>
        {
            // Узкая область воспроизводит обрезание длинных подписей в горизонтальной шкале.
            var scale = rows[1];
            scale.Measure(new Vector2(420, float.PositiveInfinity));
            scale.Arrange(UIBox2.FromDimensions(Vector2.Zero, new Vector2(420, scale.DesiredSize.Y)));
            var options = scale.Children.OfType<Container>().Single().Children.OfType<Button>().ToArray();
            Assert.That(options.Select(option => option.Position.Y).Distinct().Count(), Is.GreaterThan(1));
            foreach (var option in options)
            {
                Assert.That(option.Label.Size.X, Is.GreaterThanOrEqualTo(option.Label.DesiredSize.X));
                Assert.That(option.Position.X + option.Size.X, Is.LessThanOrEqualTo(420));
            }
        });
        await pair.RunTicksSync(1);
        await Click(rows[1].Children.OfType<Container>().Single().Children.OfType<Button>().Last());
        Assert.That(rows[2].Children.OfType<PanelContainer>().Single().Children.OfType<TextEdit>().Single().Editable, Is.True);
        await Click(yesNo[1]);
        Assert.That(rows[1].Visible, Is.False);
        Assert.That(rows[2].Children.OfType<PanelContainer>().Single().Children.OfType<TextEdit>().Single().Editable, Is.False);
        var submit = active.FindControl<Button>("SubmitButton");
        Assert.That(submit.Disabled, Is.False);
        await Click(submit);
        Assert.That(submit.Disabled, Is.True);
        await server.WaitPost(() => network.ServerSendToAll(new MsgSurveySubmission
            { Data = new SurveySubmissionResultEvent(form.Id, SurveyResult.Unavailable, []) }));
        await pair.RunTicksSync(5);
        Assert.That(submit.Disabled, Is.False);
        Assert.That(yesNo[1].Pressed, Is.True);
        await Click(submit);
        await server.WaitPost(() => network.ServerSendToAll(new MsgSurveySubmission
            { Data = new SurveySubmissionResultEvent(form.Id, SurveyResult.Success, []) }));
        await pair.RunTicksSync(5);
        Assert.That(surveysButton.HasStyleClass(StyleClass.Negative), Is.False);
        Assert.That(submit.Visible, Is.False);
        Assert.That(active.Visible, Is.False);
        Assert.That(active.FindControl<Label>("Heading").Text, Is.Not.EqualTo(form.Title));
        Assert.That(catalogBody.Children.OfType<PanelContainer>().Single().Children.Single(), Is.TypeOf<RichTextLabel>());
        await Click(active.FindControl<Button>("BackButton"));
        Assert.That(active.Visible, Is.True);
        Assert.That(active.FindControl<BoxContainer>("Sections").Children.OfType<Button>()
            .Count(button => button.Size.Y >= 46), Is.EqualTo(4));
        await client.WaitAssertion(() =>
        {
            var window = Window();
            Assert.That(window, Is.Not.Null);
            var state = new SurveyFormState(form);
            state.Set("used", ["true"]);
            state.Set("rating", ["bad"]);
            state.Set("note", ["Текст"]);
            window!.ShowCatalog([state], SurveyResult.Success);
            Assert.That(state.Refresh((_, _, _) => { }), Is.True);
            state.Set("used", ["false"]);
            Assert.That(state.Refresh((_, _, _) => { }), Is.True);
            Assert.That(state.Answers().Single().Question, Is.EqualTo("used"));
            var community = new SurveyFormState(new SurveyDefinition
            {
                Id = Guid.NewGuid(),
                Kind = "community",
                Title = "Выбор сообщества",
                Questions = [form.Questions[0]],
                Revision = 1,
            });
            window.ShowCatalog([state, community], SurveyResult.Success);
        });

        await pair.RunTicksSync(3);
        Assert.That(catalogBody.Children.OfType<PanelContainer>().Count(), Is.EqualTo(1));
        await client.WaitPost(() => active.FindControl<TabContainer>("Navigation").CurrentTab = 1);
        await pair.RunTicksSync(3);
        var communityEntry = catalogBody.Children.OfType<PanelContainer>().Single();
        await Click(communityEntry.Children.OfType<BoxContainer>().Single().Children.OfType<BoxContainer>().Single()
            .Children.OfType<Button>().Single());
        Assert.That(active.FindControl<Label>("Heading").Text, Is.EqualTo("Выбор сообщества"));
        await Click(active.FindControl<Button>("BackButton"));
        Assert.That(active.FindControl<TabContainer>("Navigation").CurrentTab, Is.EqualTo(1));
        Assert.That(catalogBody.Children.OfType<PanelContainer>().Count(), Is.EqualTo(1));
        await client.WaitPost(active.Close);
        await server.WaitPost(() => network.ServerSendToAll(new MsgSurveyCatalog { Data = catalog }));
        await pair.RunTicksSync(5);
        Assert.That(Window(), Is.Null);
        await Click(((SunriseLobbyGui) ui.ActiveScreen!).SurveysButton);
        Assert.That(Window(), Is.Not.Null);
        await server.WaitPost(() => server.ResolveDependency<IConfigurationManager>().SetCVar(SunriseCCVars.SurveysEnabled, false));
        await pair.RunTicksSync(10);
        await client.WaitAssertion(() => Assert.That(Window(), Is.Null));
        await pair.CleanReturnAsync();
    }
}
