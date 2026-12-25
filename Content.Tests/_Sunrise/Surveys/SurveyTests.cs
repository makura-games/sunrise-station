using System;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Content.Client._Sunrise.Surveys;
using Content.Server._Sunrise.Surveys;
using Content.Shared._Sunrise.Surveys;
using NUnit.Framework;

namespace Content.Tests._Sunrise.Surveys;

[TestFixture]
public sealed class SurveyTests
{
    // Снимок contracts/example.json и cases.json сервиса sunrise-surveys (v1).
    private const string Example = """
        {
            "id": "39897226-6115-4f4d-abef-a0cdef36d308",
            "revision": 1,
            "schema_version": 1,
            "kind": "playtest",
            "title": "Выносливость",
            "min_playtime_seconds": 60,
            "questions": [
                {"key":"used","label":"Пробовали механику?","type":"bool","required":true},
                {"key":"rating","label":"Как вам изменения?","type":"scale","options":[{"label":"Негативно","key":"bad","numeric_value":-1},{"label":"Нейтрально","key":"ok","numeric_value":0},{"label":"Положительно","key":"good","numeric_value":1}],"required":true,"visible_if":{"question":"used","operator":"eq","value":true}},
                {"key":"issues","label":"Что мешало?","type":"multi_choice","options":[{"key":"speed","label":"Скорость"},{"key":"other","label":"Другое"}],"enabled_if":{"question":"rating","operator":"answered"}},
                {"key":"details","type":"text","max_length":300,"required":true,"label":"Опишите проблему","visible_if":{"all":[{"question":"issues","operator":"contains","value":"other"},{"any":[{"question":"used","operator":"eq","value":true}]}]}},
                {"key":"future","type":"single_choice","label":"Что дальше?","options":[{"key":"keep","label":"Оставить"},{"key":"change","label":"Доработать"}],"enabled_if":{"question":"used","operator":"eq","value":true}}
            ]
        }
        """;

    [TestCase("""{"used":false}""", "")]
    [TestCase("""{"used":false,"rating":"ok","future":"change"}""", "future,rating")]
    [TestCase("""{"used":true}""", "rating")]
    [TestCase("""{"used":true,"rating":"good","issues":["other"]}""", "details")]
    [TestCase("""{"used":true,"rating":"ok","issues":["speed","speed"]}""", "issues")]
    [TestCase("""{"used":true,"rating":"unknown"}""", "rating")]
    [TestCase("""{"used":true,"rating":"bad","issues":["other"],"details":"Тяжело","future":"change"}""", "")]
    public void ContractCases(string json, string errors)
    {
        using var form = JsonDocument.Parse(Example);
        using var answers = JsonDocument.Parse(json);
        var values = answers.RootElement.EnumerateObject().Select(pair =>
            new SurveyAnswer(pair.Name, pair.Value.ValueKind switch
            {
                JsonValueKind.Array => pair.Value.EnumerateArray().Select(v => v.GetString()!).ToArray(),
                JsonValueKind.String => [pair.Value.GetString()!],
                _ => [pair.Value.GetRawText()],
            })).ToArray();

        var valid = SurveyValidator.Validate(SurveyMapper.Read(form.RootElement), values, out var fields);
        Assert.That(valid, Is.EqualTo(errors.Length == 0));
        Assert.That(fields, Is.EquivalentTo(errors.Split(',', StringSplitOptions.RemoveEmptyEntries)));
    }

    [Test]
    public void RejectsDuplicateQuestionsAndInvalidText()
    {
        using var doc = JsonDocument.Parse(Example);
        var form = SurveyMapper.Read(doc.RootElement);
        var used = new SurveyAnswer("used", ["true"]);
        Assert.That(SurveyValidator.Validate(form, [used, used], out _), Is.False);
        Assert.That(SurveyValidator.Validate(form, [new SurveyAnswer("used", ["false"]), new SurveyAnswer("unknown", ["x"])], out _), Is.False);
        SurveyAnswer[] answers = [used, new("rating", ["bad"]), new("issues", ["other"]), new("details", [string.Concat(Enumerable.Repeat("😀", 300))])];
        Assert.That(SurveyValidator.Validate(form, answers, out _), Is.True);
        answers[3].Values[0] += "!";
        Assert.That(SurveyValidator.Validate(form, answers, out _), Is.False);
    }

    private sealed class Handler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Assert.That(request.Headers.Authorization?.ToString(), Is.EqualTo("Bearer test-token"));
            Assert.That(request.Headers.GetValues("X-Server-Id").Single(), Is.EqualTo("alpha"));
            return Task.FromResult(respond(request));
        }
    }

    [TestCase("https://example.org")]
    [TestCase("http://localhost:8000/api/v1/")]
    [TestCase("https://example.org/api/v1")]
    public async Task CatalogEligibilityAndSubmission(string address)
    {
        var user = Guid.NewGuid();
        var sid = Guid.Parse("39897226-6115-4f4d-abef-a0cdef36d308");
        var requestId = Guid.NewGuid();
        var calls = 0;
        using var handler = new Handler(request =>
        {
            var path = request.RequestUri!.AbsolutePath;
            calls++;
            if (path == "/api/v1/game/surveys/active")
            {
                if (calls == 2)
                {
                    Assert.That(request.Headers.IfNoneMatch.Single().Tag, Is.EqualTo("\"v1\""));
                    return new HttpResponseMessage(HttpStatusCode.NotModified);
                }

                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Headers = { ETag = new System.Net.Http.Headers.EntityTagHeaderValue("\"v1\"") },
                    Content = new StringContent("{\"server_id\":\"alpha\",\"surveys\":[" + Example + "]}"),
                };
            }

            Assert.That(request.Content!.Headers.ContentLength, Is.GreaterThan(0));
            using var doc = JsonDocument.Parse(request.Content.ReadAsStream());
            var root = doc.RootElement;
            if (path.EndsWith("/eligibility", StringComparison.Ordinal))
            {
                Assert.That(root.GetProperty("survey_ids")[0].GetGuid(), Is.EqualTo(sid));
                Assert.That(root.GetProperty("players")[0].GetProperty("user_id").GetGuid(), Is.EqualTo(user));
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(JsonSerializer.Serialize(new
                    {
                        players = new[] { new { user_id = user, available = new[] { new { survey_id = sid, revision = 1 } } } },
                    })),
                };
            }

            Assert.That(path, Is.EqualTo($"/api/v1/game/surveys/{sid}/submissions"));
            Assert.That(root.GetProperty("request_id").GetGuid(), Is.EqualTo(requestId));
            Assert.That(root.GetProperty("round_id").GetInt32(), Is.EqualTo(24));
            Assert.That(root.GetProperty("player").GetProperty("ckey").GetString(), Is.EqualTo("Test"));
            Assert.That(root.GetProperty("answers").GetProperty("used").GetBoolean(), Is.False);
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("{\"code\":\"already_processed\"}"),
            };
        });

        using var client = new SurveyApiClient(new Uri(address), "alpha", "test-token", 5, handler);
        var catalog = await client.RefreshAsync(null);
        Assert.That(await client.RefreshAsync(catalog), Is.SameAs(catalog));
        var eligible = await client.EligibleAsync(catalog, [new SurveyPlayer(user, 120)]);
        Assert.That(eligible[user].Single(), Is.EqualTo(new SurveyVersion(sid, 1)));
        var values = SurveyMapper.Answers(catalog.Forms.Single(), [new SurveyAnswer("used", ["false"])]);
        var receipt = await client.SubmitAsync(sid, new SurveySubmission(requestId, 1,
            new SurveyAccount(user, 120, "Test"), "alpha", 24, values));
        Assert.That(receipt.Result, Is.EqualTo(SurveyResult.Success));
    }

    [TestCase(409, "already_submitted", SurveyResult.AlreadySubmitted)]
    [TestCase(409, "revision_mismatch", SurveyResult.RevisionMismatch)]
    [TestCase(410, "survey_closed", SurveyResult.Closed)]
    [TestCase(403, "insufficient_playtime", SurveyResult.InsufficientPlaytime)]
    [TestCase(429, "rate_limited", SurveyResult.RateLimited)]
    [TestCase(503, "service_unavailable", SurveyResult.Unavailable)]
    public async Task MapsRejectedSubmissions(int status, string detail, SurveyResult expected)
    {
        using var handler = new Handler(_ => new HttpResponseMessage((HttpStatusCode) status)
        {
            Content = new StringContent(JsonSerializer.Serialize(new { detail })),
        });
        using var client = new SurveyApiClient(new Uri("https://example.org"), "alpha", "test-token", 5, handler);
        var account = new SurveyAccount(Guid.NewGuid(), 120, "Test");
        var submission = new SurveySubmission(Guid.NewGuid(), 1, account, "alpha", null, new() { ["used"] = false });
        var receipt = await client.SubmitAsync(Guid.NewGuid(), submission);
        Assert.That(receipt.Result, Is.EqualTo(expected));
    }

    [Test]
    public void InvalidCatalogCannotReplaceSnapshot()
    {
        var current = new SurveyCatalog([], null);
        using var handler = new Handler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("{\"server_id\":\"alpha\",\"surveys\":[{\"schema_version\":2}]}"),
        });
        using var client = new SurveyApiClient(new Uri("https://example.org"), "alpha", "test-token", 5, handler);
        Assert.ThrowsAsync<JsonException>(async () => await client.RefreshAsync(current));
    }

    [Test]
    public void FormStateClearsHiddenQuestionAnswersOnRefresh()
    {
        var form = new SurveyDefinition
        {
            Id = Guid.NewGuid(),
            Kind = "playtest",
            Title = "Оценка",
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
                    Options = [new SurveyOption { Key = "bad", Label = "Плохо" }],
                },
                new SurveyQuestion
                {
                    Key = "note",
                    Label = "Почему?",
                    Type = SurveyQuestionType.Text,
                    MaxLength = 100,
                    EnabledIf = new SurveyCondition { Question = "rating", Operator = SurveyOperator.Eq, Value = "bad" },
                },
            ],
        };

        var state = new SurveyFormState(form);
        state.Set("used", ["true"]);
        state.Set("rating", ["bad"]);
        state.Set("note", ["Текст"]);
        Assert.That(state.Refresh((_, _, _) => { }), Is.True);

        state.Set("used", ["false"]);
        Assert.That(state.Refresh((_, _, _) => { }), Is.True);
        Assert.That(state.Answers().Single().Question, Is.EqualTo("used"));
    }

    [TestCase(0, 360000, 1800, true)]
    [TestCase(7200, 7200, 1800, true)]
    [TestCase(7200, 7201, 1800, false)]
    [TestCase(7200, 3600, 1799, false)]
    [TestCase(7200, 3599, 1800, false)]
    [TestCase(7200, 3600, 1800, true)]
    public void PlaytimeLimitsIgnoreLegacyAccountAge(int maximum, int seconds, int role, bool expected)
    {
        using var doc = JsonDocument.Parse($$"""
            {
              "schema_version": 1, "id": "{{Guid.NewGuid()}}", "revision": 1,
              "kind": "community", "title": "Карты", "min_account_days": 5,
              "min_playtime_seconds": 3600, "max_playtime_seconds": {{maximum}},
              "role_tracker": "JobDoctor", "min_role_seconds": 1800,
              "questions": [{"type": "bool", "key": "ok", "label": "Обновить?"}]
            }
            """);
        var form = SurveyMapper.Read(doc.RootElement);
        var times = new System.Collections.Generic.Dictionary<string, long> { ["JobDoctor"] = role };
        Assert.That(Content.Server._Sunrise.Surveys.SurveySystem.MeetsPlaytime(form, seconds, times), Is.EqualTo(expected));
    }

    [TestCase("[]")]
    [TestCase("""[{"key":"a","label":"A","type":"bool"},{"key":"b","label":"B","type":"bool"}]""")]
    [TestCase("""[{"key":"a","label":"A","type":"text","max_length":100}]""")]
    public void InvalidPollIsRejected(string questions)
    {
        using var doc = JsonDocument.Parse($$"""
            {
              "schema_version": 1, "id": "{{Guid.NewGuid()}}", "revision": 1,
              "kind": "community", "title": "Карты", "questions": {{questions}}
            }
            """);
        Assert.Throws<JsonException>(() => SurveyMapper.Read(doc.RootElement));
    }

    private static SurveyDefinition ReadWithContexts(string contexts)
    {
        var json = Example.Replace("\"revision\": 1,", $"\"revision\": 1, \"contexts\": {contexts},");
        Assert.That(json, Is.Not.EqualTo(Example));
        using var doc = JsonDocument.Parse(json);
        return SurveyMapper.Read(doc.RootElement);
    }

    [Test]
    public void RoundContextsKeepKnownTypesOnly()
    {
        using var plain = JsonDocument.Parse(Example);
        Assert.That(SurveyMapper.Read(plain.RootElement).Contexts, Is.Empty);

        var form = ReadWithContexts(
            """["job:SalvageSpecialist","rule:Nukeops","future:Thing","job:","Security","preset:Zombie","job:SalvageSpecialist"]""");
        Assert.That(form.Contexts, Is.EqualTo(new[] { "job:SalvageSpecialist", "rule:Nukeops", "preset:Zombie" }));
    }

    [Test]
    public void RoundContextMatchesRolesAndCountsRulesForParticipantsOnly()
    {
        var clown = Guid.NewGuid();
        var observer = Guid.NewGuid();
        var absent = Guid.NewGuid();
        var round = new SurveyRoundContext();
        Assert.That(round.Empty, Is.True);
        round.Add(clown, SurveyRoundContext.Job, "Clown");
        round.Add(clown, SurveyRoundContext.Department, "Service");
        round.Add(clown, SurveyRoundContext.Antag, "Traitor");
        round.AddPlayer(observer);
        round.AddRule("Nukeops");
        round.AddPreset("Secret");
        round.AddPreset("SunriseCultWar");
        Assert.That(round.Empty, Is.False);

        var general = ReadWithContexts("[]");
        var job = ReadWithContexts("""["job:Mime","job:Clown"]""");
        var department = ReadWithContexts("""["department:Service"]""");
        var antag = ReadWithContexts("""["antag:Traitor"]""");
        var rule = ReadWithContexts("""["department:Security","rule:Nukeops"]""");
        var other = ReadWithContexts("""["job:Captain","rule:Zombie"]""");
        var preset = ReadWithContexts("""["preset:SunriseCultWar"]""");
        var otherPreset = ReadWithContexts("""["preset:Nukeops","preset:Zombie"]""");
        Assert.Multiple(() =>
        {
            Assert.That(round.Matches(clown, general), Is.False);
            Assert.That(round.Matches(clown, job), Is.True);
            Assert.That(round.Matches(clown, department), Is.True);
            Assert.That(round.Matches(clown, antag), Is.True);
            Assert.That(round.Matches(clown, rule), Is.True);
            Assert.That(round.Matches(clown, other), Is.False);

            // Режим раунда и режим, выбранный правилом Secret, засчитываются оба.
            Assert.That(round.Matches(clown, preset), Is.True);
            Assert.That(round.Matches(clown, ReadWithContexts("""["preset:Secret"]""")), Is.True);
            // Одноимённое правило режимом не считается.
            Assert.That(round.Matches(clown, otherPreset), Is.False);

            // Наблюдатель застал режим раунда, но чужие должности ему не засчитываются.
            Assert.That(round.Matches(observer, rule), Is.True);
            Assert.That(round.Matches(observer, preset), Is.True);
            Assert.That(round.Matches(observer, job), Is.False);

            // Игрок, которого в раунде не было, режим не застал.
            Assert.That(round.Matches(absent, rule), Is.False);
            Assert.That(round.Matches(absent, preset), Is.False);
        });
    }
}
