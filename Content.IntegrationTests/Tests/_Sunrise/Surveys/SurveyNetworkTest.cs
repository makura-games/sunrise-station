using System;
using System.IO;
using Content.Server._Sunrise.Surveys;
using Content.Shared._Sunrise.Surveys;
using Robust.Shared.Serialization;

namespace Content.IntegrationTests.Tests._Sunrise.Surveys;

[TestFixture]
[NonParallelizable]
public sealed class SurveyNetworkTest
{
    [Test]
    public async Task ServerAndClientReadSurveyEvents()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var id = Guid.NewGuid();
        using var buffer = new MemoryStream();
        await pair.Server.WaitAssertion(() =>
        {
            Assert.That(pair.Server.System<SurveySystem>().RequestRefresh(), Is.False);
            var form = new SurveyDefinition
            {
                Id = id,
                Revision = 1,
                Kind = "playtest",
                Title = "Плейтест",
                Questions =
                [
                    new SurveyQuestion { Key = "used", Type = SurveyQuestionType.Bool, Label = "Пробовали?" },
                    new SurveyQuestion
                    {
                        Key = "score",
                        Type = SurveyQuestionType.Scale,
                        Label = "Оценка",
                        Options =
                        [
                            new SurveyOption { Key = "ok", Label = "Норм", NumericValue = 0 },
                            new SurveyOption { Key = "good", Label = "Хорошо", NumericValue = 1 },
                        ],
                        VisibleIf = new SurveyCondition { Question = "used", Operator = SurveyOperator.Eq, Value = "true" },
                    },
                ],
            };
            var serializer = pair.Server.ResolveDependency<IRobustSerializer>();
            serializer.Serialize(buffer, new AvailableSurveysEvent([form], true, SurveyResult.Success));
            serializer.Serialize(buffer, new SurveySubmissionResultEvent(id, SurveyResult.Invalid, ["score"]));
        });

        await pair.Client.WaitAssertion(() =>
        {
            buffer.Position = 0;
            var serializer = pair.Client.ResolveDependency<IRobustSerializer>();
            var catalog = serializer.Deserialize<AvailableSurveysEvent>(buffer);
            Assert.That(catalog.Surveys[0].Id, Is.EqualTo(id));
            Assert.That(catalog.Surveys[0].Questions[1].Options[1].NumericValue, Is.EqualTo(1));
            Assert.That(catalog.Surveys[0].Questions[1].VisibleIf?.Question, Is.EqualTo("used"));
            Assert.That(serializer.Deserialize<SurveySubmissionResultEvent>(buffer).Fields[0], Is.EqualTo("score"));
            buffer.SetLength(0);
            serializer.Serialize(buffer, new RequestSurveysEvent());
            serializer.Serialize(buffer, new SubmitSurveyEvent(id, 1, [new SurveyAnswer("used", ["false"])]));
        });

        await pair.Server.WaitAssertion(() =>
        {
            buffer.Position = 0;
            var serializer = pair.Server.ResolveDependency<IRobustSerializer>();
            Assert.That(serializer.Deserialize(buffer), Is.TypeOf<RequestSurveysEvent>());
            var submission = serializer.Deserialize<SubmitSurveyEvent>(buffer);
            Assert.That(submission.Answers[0].Values[0], Is.EqualTo("false"));
        });
        await pair.CleanReturnAsync();
    }
}
