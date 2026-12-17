#nullable enable
using System;
using System.Collections.Generic;
using Content.Client._Sunrise.Surveys;
using Content.Shared._Sunrise.Surveys;
using Robust.Shared.GameObjects;
using Robust.Shared.Network;
using Robust.Shared.Network.Messages;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests._Sunrise.Surveys;

[TestFixture]
public sealed class SurveyNetworkTest
{
    [Test]
    public async Task LobbyResponsesDoNotWaitForWorldTicks()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings
        {
            InLobby = true,
            Dirty = true,
        });
        var id = Guid.NewGuid();
        var catalog = new AvailableSurveysEvent([new SurveyDefinition
        {
            Id = id,
            Revision = 1,
            Kind = "playtest",
            Title = "Опрос",
            Questions = [new SurveyQuestion { Key = "used", Type = SurveyQuestionType.Bool, Label = "Пробовали?" }],
        }], false, SurveyResult.Success);
        AvailableSurveysEvent? receivedCatalog = null;
        var libraries = new List<SurveyLibraryEvent>();
        PetitionResponseEvent? petitions = null;
        SurveySubmissionResultEvent? receipt = null;
        var legacyReceived = false;
        var futureTick = GameTick.Zero;
        void OnEntityMessage(object? sender, object message)
        {
            if (message is AvailableSurveysEvent)
                legacyReceived = true;
        }

        var clientNet = (IEntityNetworkManager) pair.Client.EntMan;
        await pair.Client.WaitPost(() =>
        {
            var surveys = pair.Client.System<SurveySystem>();
            surveys.CatalogReceived += data => receivedCatalog = data;
            surveys.LibraryReceived += libraries.Add;
            surveys.PetitionsReceived += data => petitions = data;
            surveys.ResultReceived += data => receipt = data;
            clientNet.ReceivedSystemMessage += OnEntityMessage;
            futureTick = pair.Client.ResolveDependency<IGameTiming>().CurTick + 1000;
        });
        try
        {
            await pair.Server.WaitPost(() =>
            {
                var network = pair.Server.ResolveDependency<IServerNetManager>();
                // Старая доставка ожидает тик мира. Новые ответы должны прийти раньше него, в том числе в лобби.
                network.ServerSendToAll(new MsgEntity
                {
                    Type = EntityMessageType.SystemMessage,
                    SourceTick = futureTick,
                    SystemMessage = catalog,
                });
                network.ServerSendToAll(new MsgSurveyCatalog { Data = catalog });
                network.ServerSendToAll(new MsgSurveyLibrary
                    { Data = new SurveyLibraryEvent([new SurveyLibraryItem(id, "История", true, null)], null) });
                network.ServerSendToAll(new MsgSurveyLibrary
                    { Data = new SurveyLibraryEvent(null, new SurveyReport("Отчёт", 1, 5, [])) });
                network.ServerSendToAll(new MsgSurveyPetitions
                    { Data = new PetitionResponseEvent(SurveyResult.Success, new PetitionPage([], false, false)) });
                network.ServerSendToAll(new MsgSurveySubmission
                    { Data = new SurveySubmissionResultEvent(id, SurveyResult.Invalid, ["used"]) });
            });
            await pair.RunTicksSync(5);
            await pair.Client.WaitAssertion(() =>
            {
                Assert.That(pair.Client.ResolveDependency<IGameTiming>().CurTick, Is.LessThan(futureTick));
                Assert.That(legacyReceived, Is.False);
                Assert.That(receivedCatalog?.Surveys[0].Id, Is.EqualTo(id));
                Assert.That(receivedCatalog?.Surveys[0].Questions[0].Label, Is.EqualTo("Пробовали?"));
                Assert.That(libraries, Has.Count.EqualTo(2));
                Assert.That(libraries[0].Items?[0].Id, Is.EqualTo(id));
                Assert.That(libraries[1].Report?.Total, Is.EqualTo(5));
                Assert.That(petitions?.Data, Is.Not.Null);
                Assert.That(receipt?.Fields, Is.EqualTo(new[] { "used" }));
            });
        }
        finally
        {
            await pair.Client.WaitPost(() => clientNet.ReceivedSystemMessage -= OnEntityMessage);
        }

        await pair.CleanReturnAsync();
    }
}
