#nullable enable
using System;
using System.Linq;
using System.Numerics;
using Content.Client._Sunrise.Lobby.UI;
using Content.Client._Sunrise.Surveys;
using Content.Client._Sunrise.Surveys.UI;
using Content.Client.Stylesheets;
using Content.IntegrationTests.Pair;
using Content.Shared._Sunrise.SunriseCCVars;
using Content.Shared._Sunrise.Surveys;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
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
            Assert.That(active!.Visible, Is.True);
            Assert.That(active.FindControl<Button>("SubmitButton").Visible, Is.False);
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
            Assert.That(active.FindControl<Label>("Heading").Text, Is.Not.EqualTo(ctx.Form.Title));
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

        await ctx.ClickControl(() => ctx.FindWindow()!.FindControl<BoxContainer>("Body")
            .Children.OfType<PanelContainer>().Single()
            .Children.OfType<BoxContainer>().Single()
            .Children.OfType<BoxContainer>().Single()
            .Children.OfType<Button>().Single());
        await ctx.Pair.Client.WaitAssertion(() => Assert.That(
            ctx.FindWindow()!.FindControl<Label>("Heading").Text,
            Is.EqualTo("Выбор сообщества")));

        await ctx.ClickControl(() => ctx.FindWindow()!.FindControl<Button>("BackButton"));
        await ctx.Pair.Client.WaitAssertion(() =>
        {
            var active = ctx.FindWindow()!;
            Assert.That(active.FindControl<TabContainer>("Navigation").CurrentTab, Is.EqualTo(1));
            Assert.That(active.FindControl<BoxContainer>("Body").Children.OfType<PanelContainer>().Count(), Is.EqualTo(1));
        });
    }

    private async Task<SurveyLobbyContext> CreateSurveyLobbyContext(bool enableAndOpen = true)
    {
        var pair = await PoolManager.GetServerClient(new PoolSettings
        {
            InLobby = true,
            Dirty = true,
        });
        var form = CreateTestForm();
        var ctx = new SurveyLobbyContext(pair, form);
        if (enableAndOpen)
        {
            await ctx.Pair.Server.WaitPost(() => ctx.Pair.Server.ResolveDependency<IConfigurationManager>()
                .SetCVar(SunriseCCVars.SurveysEnabled, true));
            await ctx.Pair.RunTicksSync(10);
            await ctx.SendCatalog(new AvailableSurveysEvent([form], true, SurveyResult.Success));
        }

        return ctx;
    }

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

        public async Task ClickControl(Func<Control> getButton)
        {
            Control button = null!;
            ScreenCoordinates point = default;
            Vector2 relativePos = default;
            Vector2 relativePixelPos = default;
            await Pair.Client.WaitPost(() =>
            {
                button = getButton();
                point = new ScreenCoordinates(button.GlobalPixelPosition + button.PixelSize / 2, button.Window?.Id ?? default);
                relativePos = point.Position / button.UIScale - button.GlobalPosition;
                relativePixelPos = point.Position - button.GlobalPixelPosition;
            });
            foreach (var direction in new[] { BoundKeyState.Down, BoundKeyState.Up })
            {
                await Pair.Client.DoGuiEvent(button, new GUIBoundKeyEventArgs(
                    EngineKeyFunctions.UIClick,
                    direction,
                    point,
                    false,
                    relativePos,
                    relativePixelPos));
                await Pair.RunTicksSync(1);
            }
        }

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
