#nullable enable
using System.Linq;
using Content.Client._Sunrise.Lobby.UI;
using Content.Client._Sunrise.Surveys;
using Content.Client._Sunrise.Surveys.UI;
using Content.Shared._Sunrise.Surveys;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Configuration;
using Robust.Shared.Input;
using Robust.Shared.Map;
using Vars = Content.Shared._Sunrise.SunriseCCVars.SunriseCCVars;
using ServerSurveys = Content.Server._Sunrise.Surveys.SurveySystem;

namespace Content.IntegrationTests.Tests._Sunrise.Surveys;

[TestFixture]
[NonParallelizable]
public sealed class SurveyComposeTest
{
    // На чистом стенде публикуем contracts/example.json для всех серверов с min_playtime_seconds = 0.
    // Для проверки отчёта задаём results_visibility = after_submit и SURVEY_TEST_RESULTS = 1.
    [Test]
    [Explicit("Требуется отдельный локальный sunrise-surveys с серверами alpha и beta.")]
    public async Task SubmitThroughLobbyAndCheckSecondServer()
    {
        var url = Environment.GetEnvironmentVariable("SURVEY_TEST_URL");
        Assert.That(url, Is.Not.Null.And.Not.Empty);
        Assert.That(new Uri(url!).IsLoopback, Is.True);
        await using var pair = await PoolManager.GetServerClient(new PoolSettings
        {
            InLobby = true,
            Fresh = true,
            Destructive = true,
        });
        var client = pair.Client;
        var server = pair.Server;
        var ui = client.ResolveDependency<IUserInterfaceManager>();
        var cfg = server.ResolveDependency<IConfigurationManager>();
        var controller = ui.GetUIController<SurveyUIController>();
        AvailableSurveysEvent? catalog = null;
        PetitionResponseEvent? petitions = null;
        SurveyLibraryEvent? library = null;
        SurveySubmissionResultEvent? receipt = null;
        await client.WaitPost(() =>
        {
            var surveys = client.System<SurveySystem>();
            surveys.PetitionsReceived += data => petitions = data;
            surveys.LibraryReceived += data => library = data;
            // Тихий каталог для счётчика приходит без запроса клиента и ответом на открытие окна не считается.
            surveys.CatalogReceived += data =>
            {
                if (!data.Passive)
                    catalog = data;
            };
            surveys.ResultReceived += data => receipt = data;
        });

        async Task Configure(string id)
        {
            var token = Environment.GetEnvironmentVariable("SURVEY_TEST_" + id.ToUpperInvariant());
            Assert.That(token, Is.Not.Null.And.Not.Empty);
            await server.WaitPost(() =>
            {
                cfg.SetCVar(Vars.SurveysEnabled, false);
                cfg.SetCVar(Vars.SurveysApiUrl, url!);
                cfg.SetCVar(Vars.SurveysApiToken, token!);
                cfg.SetCVar(Vars.SurveysServerId, id);
                cfg.SetCVar(Vars.SurveysApiTimeout, 2);
                cfg.SetCVar(Vars.SurveysEnabled, true);
            });
            await pair.RunTicksSync(10);
        }

        async Task Wait(Func<bool> done)
        {
            for (var i = 0; i < 180 && !done(); i++)
            {
                await Task.Delay(50);
                await pair.RunTicksSync(3);
            }
            await server.WaitAssertion(() => Assert.That(done(), Is.True, server.System<ServerSurveys>().GetStatus()));
        }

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


        // До отправки один и тот же игрок должен видеть форму на обоих серверах.
        await Configure("beta");
        await client.WaitPost(controller.OpenManually);
        await Wait(() => catalog != null);
        Assert.That(catalog!.Result, Is.EqualTo(SurveyResult.Success));
        var sharedId = catalog.Surveys.Single().Id;
        await server.WaitPost(() => cfg.SetCVar(Vars.SurveysEnabled, false));
        await pair.RunTicksSync(10);
        catalog = null;
        await Configure("alpha");
        await Click(((SunriseLobbyGui) ui.ActiveScreen!).SurveysButton);
        await Wait(() => catalog != null);
        Assert.That(catalog!.Result, Is.EqualTo(SurveyResult.Success));
        Assert.That(catalog.Surveys.Single().Id, Is.EqualTo(sharedId));
        var window = ui.WindowRoot.Children.OfType<SurveyWindow>().Single();
        var catalogBody = window.FindControl<BoxContainer>("Body");
        var entry = catalogBody.Children.OfType<PanelContainer>().Single();
        Assert.That(window.FindControl<Button>("SubmitButton").Visible, Is.False);
        await Click(entry.Children.OfType<BoxContainer>().Single().Children.OfType<BoxContainer>().Single()
            .Children.OfType<Button>().Single());
        await pair.RunTicksSync(3);
        Assert.That(window.FindControl<Button>("BackButton").Visible, Is.True);
        Assert.That(window.FindControl<TabContainer>("Navigation").TabsVisible, Is.False);
        var rows = catalogBody.Children.OfType<PanelContainer>().SelectMany(panel => panel.Children)
            .OfType<SurveyQuestionControl>().ToArray();
        await Click(rows[0].Children.OfType<BoxContainer>().Single().Children.OfType<Button>().First());
        if (window.FindControl<BoxContainer>("Pages").Visible)
        {
            Assert.That(rows[1].Visible, Is.False);
            await Click(window.FindControl<Button>("NextButton"));
            Assert.That(rows[1].Visible, Is.True);
        }

        await Click(rows[1].Children.OfType<BoxContainer>().Single().Children.OfType<Button>().Last());
        await Click(rows[2].Children.OfType<BoxContainer>().Single().Children.OfType<CheckBox>().First());
        await server.WaitAssertion(() => Assert.That(server.System<ServerSurveys>().HttpRequests, Is.EqualTo(2)));
        var submit = window.FindControl<Button>("SubmitButton");
        Assert.That(submit.Disabled, Is.False);
        await Click(submit);
        await Wait(() => receipt != null);
        Assert.That(receipt!.Result, Is.EqualTo(SurveyResult.Success));
        Assert.That(submit.Visible, Is.False);
        await server.WaitPost(() => cfg.SetCVar(Vars.SurveysEnabled, false));
        await pair.RunTicksSync(10);
        catalog = null;
        await Configure("beta");
        await client.WaitPost(controller.OpenManually);
        await Wait(() => catalog != null);
        Assert.That(catalog!.Result, Is.EqualTo(SurveyResult.Success));
        Assert.That(catalog.Surveys, Is.Empty);
        window = ui.WindowRoot.Children.OfType<SurveyWindow>().Single();
        async Task Tab(int index)
        {
            await Click(window.FindControl<BoxContainer>("Sections").Children.OfType<Button>().ElementAt(index));
            await pair.RunTicksSync(4);
        }

        long Requests() => server.System<ServerSurveys>().HttpRequests;
        await server.WaitAssertion(() => Assert.That(Requests(), Is.EqualTo(2)));
        await client.WaitPost(window.Close);
        catalog = null;
        await client.WaitPost(controller.OpenManually);
        await Wait(() => catalog != null);
        await Tab(1);
        await Tab(3);
        await Wait(() => library != null);
        var item = library!.Items!.Single(i => i.Id == sharedId);
        Assert.That(item.SubmittedAt, Is.Not.Null);
        if (Environment.GetEnvironmentVariable("SURVEY_TEST_RESULTS") == "1")
        {
            Assert.That(item.CanView, Is.True);
            library = null;
            var button = window.FindControl<BoxContainer>("Body").Children.OfType<PanelContainer>()
                .SelectMany(p => p.Children).OfType<BoxContainer>()
                .SelectMany(row => row.Children).OfType<Button>().Single(b => b.ToolTip == item.Title);
            await Click(button);
            await Wait(() => library != null);
            Assert.That(library!.Report!.Total, Is.EqualTo(1));
            await server.WaitAssertion(() => Assert.That(Requests(), Is.EqualTo(2)));
            Assert.That(library.Report.Questions[0].Answered, Is.EqualTo(1));
            library = null;
            var back = window.FindControl<Button>("BackButton");
            Assert.That(back.Disabled, Is.False);
            await Click(back);
            await Wait(() => library?.Items != null);
            Assert.That(back.Visible, Is.False);
        }

        // На стенде должна быть одна одобренная петиция для обоих серверов с целью 1 и без порога.
        if (Environment.GetEnvironmentVariable("SURVEY_TEST_PETITIONS") == "1")
        {
            async Task<PetitionItem> PetitionClick(Button? control = null)
            {
                petitions = null;
                await pair.RunTicksSync(3);
                if (control == null)
                {
                    await Tab(2);
                    Assert.That(petitions, Is.Null);
                    return catalog!.Petitions!.Items.Single();
                }
                else
                    await Click(control);
                await Wait(() => petitions != null);
                Assert.That(petitions!.Result, Is.EqualTo(SurveyResult.Success));
                return petitions.Data!.Items.Single();
            }

            BoxContainer PetitionCard() => window.FindControl<BoxContainer>("Body").Children.OfType<PanelContainer>()
                .Single().Children.OfType<BoxContainer>().Single();
            Button Signature() => PetitionCard().Children.OfType<BoxContainer>().Single().Children.OfType<Button>().Single();
            var before = await PetitionClick();
            Assert.That(before.Signed, Is.False);
            await server.WaitAssertion(() => Assert.That(Requests(), Is.EqualTo(2)));
            // Обновление явно запрашивает каталог и персональный снимок. Повторный показ вкладки читает кэш.
            petitions = null;
            var filters = window.FindControl<BoxContainer>("PetitionFilters");
            var refresh = window.FindControl<Button>("RetryButton");
            catalog = null;
            await Click(refresh);
            Assert.That(refresh.Disabled, Is.True);
            Assert.That(filters.Visible, Is.True);
            Assert.That(refresh.Visible, Is.True);
            await Wait(() => catalog != null);
            Assert.That(petitions, Is.Null);
            await server.WaitAssertion(() => Assert.That(Requests(), Is.EqualTo(4)));
            var card = PetitionCard();
            var signButton = Signature();
            var signed = await PetitionClick(signButton);
            Assert.That(PetitionCard(), Is.SameAs(card));
            Assert.That(Signature(), Is.SameAs(signButton));
            await server.WaitAssertion(() => Assert.That(Requests(), Is.EqualTo(5)));
            Assert.That(signed.Signed, Is.True);
            Assert.That(signed.Signatures, Is.EqualTo(1));
            Assert.That(PetitionCard().Children.OfType<ProgressBar>().Single().Value,
                Is.EqualTo(1));

            catalog = null;
            await Configure("alpha");
            await client.WaitPost(controller.OpenManually);
            await Wait(() => catalog != null);
            window = ui.WindowRoot.Children.OfType<SurveyWindow>().Single();
            var shared = await PetitionClick();
            Assert.That(shared.Id, Is.EqualTo(signed.Id));
            Assert.That(shared.Signed, Is.True);
            var withdrawn = await PetitionClick(Signature());
            Assert.That(withdrawn.Signed, Is.False);
            Assert.That(withdrawn.Signatures, Is.Zero);

            if (!petitions!.Data!.Pending)
            {
                await Click(window.FindControl<Button>("NewPetitionButton"));
                await client.WaitPost(() =>
                {
                    PetitionCard().Children.OfType<LineEdit>().Single().InsertAtCursor("Петиция");
                    PetitionCard().Children.OfType<PanelContainer>().Single().Children.OfType<TextEdit>().Single().InsertAtCursor("Описание");
                });
                await pair.RunTicksSync(3);
                var remaining = await PetitionClick(window.FindControl<Button>("ProposalButton"));
                Assert.That(remaining.Id, Is.EqualTo(signed.Id));
                Assert.That(petitions.Data!.Pending, Is.True);
                Assert.That(petitions.Data.Proposals.First().Title, Is.EqualTo("Петиция"));
                Assert.That(petitions.Data.Proposals.First().State, Is.EqualTo("pending"));
                Assert.That(window.FindControl<Button>("OwnButton").Pressed, Is.True);
                Assert.That(window.FindControl<Button>("PublicButton").Pressed, Is.False);
                petitions = null;
                await Click(window.FindControl<Button>("PublicButton"));
                Assert.That(petitions, Is.Null);
                Assert.That(window.FindControl<Button>("OwnButton").Pressed, Is.False);
                Assert.That(window.FindControl<Button>("PublicButton").Pressed, Is.True);
            }
        }

        await pair.CleanReturnAsync();
    }
}
