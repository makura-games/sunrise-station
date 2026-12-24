using System.Diagnostics;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Content.Shared._Sunrise.Surveys;

namespace Content.Server._Sunrise.Surveys;

public sealed record SurveyPlayer(Guid UserId, long PlaytimeSeconds)
{
    public int? AccountDays { get; init; }
    public Dictionary<string, long> Trackers { get; init; } = new();
}

public sealed record SurveyAccount(Guid UserId, long PlaytimeSeconds, string Ckey)
{
    public int? AccountDays { get; init; }
    public Dictionary<string, long> Trackers { get; init; } = new();
}

public sealed record SurveySubmission(Guid RequestId, int Revision, SurveyAccount Player,
    string ServerId, int? RoundId, Dictionary<string, object> Answers);
public sealed record SurveyReceipt(SurveyResult Result, string[] Fields);
public sealed record SurveyCatalog(SurveyDefinition[] Forms, string? ETag)
{
    public Dictionary<Guid, Guid> PetitionAuthors { get; init; } = new();
    public PetitionItem[] Petitions { get; init; } = [];
}

public sealed record SurveyLibrary(SurveyLibraryItem[] Items, Dictionary<Guid, SurveyReport> Reports);
public sealed record SurveyPlayerState(HashSet<Guid> Completed, HashSet<Guid> Signed, bool Pending,
    Dictionary<string, SurveyLibrary> Libraries)
{
    public PetitionProposal[] Proposals { get; init; } = [];
}
public sealed record PetitionChange(SurveyResult Result, int Signatures = 0, Guid Id = default);

public sealed record SurveyVersion(Guid SurveyId, int Revision);

/// <summary>Работает только со снимками данных, без доступа к игровым сессиям.</summary>
public sealed class SurveyApiClient : IDisposable
{
    private sealed record Eligibility(EligiblePlayer[] Players);
    private sealed record EligiblePlayer(Guid UserId, SurveyVersion[] Available);

    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        // Тело отправляется как JSON, без HTML. Не раздуваем кириллицу escape-последовательностями.
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };
    private long _requests;
    public long Requests => Interlocked.Read(ref _requests);
    public event Action<string, int, long>? Timed;
    private readonly HttpClient _client;
    private readonly string _server;
    private readonly CancellationTokenSource _stop = new();

    public SurveyApiClient(Uri url, string server, string token, int timeout, HttpMessageHandler? handler = null)
    {
        _server = server;
        // В конфигурации допускаются корень сервиса и адрес API с версией.
        var root = url.AbsoluteUri.TrimEnd('/');
        if (root.EndsWith("/api/v1", StringComparison.Ordinal))
            root = root[..^"/api/v1".Length];

        _client = new HttpClient(handler ?? new HttpClientHandler { AllowAutoRedirect = false })
        {
            BaseAddress = new Uri(root + "/api/v1/game/surveys/"),
            Timeout = TimeSpan.FromSeconds(timeout),
            MaxResponseContentBufferSize = 4 * 1024 * 1024,
        };
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        _client.DefaultRequestHeaders.Add("X-Server-Id", server);
    }

    private async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, string operation)
    {
        Interlocked.Increment(ref _requests);
        var timer = Stopwatch.StartNew();
        var status = 0;
        try
        {
            var response = await _client.SendAsync(request, _stop.Token).ConfigureAwait(false);
            status = (int) response.StatusCode;
            return response;
        }
        finally
        {
            Timed?.Invoke(operation, status, timer.ElapsedMilliseconds);
        }
    }

    private async Task<HttpResponseMessage> PostAsync(string path, HttpContent body, string operation)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, path);
        request.Content = body;
        return await SendAsync(request, operation).ConfigureAwait(false);
    }

    public async Task<SurveyPlayerState> StateAsync(Guid userId)
    {
        using var response = await PostAsync("../player-state", Body(new { userId }), "player-state").ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        var bytes = await response.Content.ReadAsByteArrayAsync().ConfigureAwait(false);
        var state = JsonSerializer.Deserialize<SurveyPlayerState>(bytes, Json) ?? throw new JsonException();
        if (state.Completed == null || state.Signed == null || state.Libraries == null)
            throw new JsonException("Invalid player state");
        return state;
    }

    public async Task<SurveyCatalog> RefreshAsync(SurveyCatalog? current)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "active");
        if (current?.ETag != null)
            request.Headers.IfNoneMatch.Add(EntityTagHeaderValue.Parse(current.ETag));

        using var response = await SendAsync(request, "catalog").ConfigureAwait(false);
        if (response.StatusCode == HttpStatusCode.NotModified && current != null)
            return current;

        response.EnsureSuccessStatusCode();
        using var doc = JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync().ConfigureAwait(false));
        var root = doc.RootElement;
        if (root.GetProperty("server_id").GetString() != _server)
            throw new JsonException("Unexpected server");

        var forms = root.GetProperty("surveys").EnumerateArray().Select(SurveyMapper.Read).ToArray();
        if (forms.DistinctBy(f => f.Id).Count() != forms.Length)
            throw new JsonException("Duplicate survey");

        var petitions = root.TryGetProperty("petitions", out var items)
            ? items.Deserialize<PetitionItem[]>(Json) ?? throw new JsonException()
            : [];
        // Идентификаторы авторов остаются на сервере.
        var catalog = new SurveyCatalog(forms, response.Headers.ETag?.ToString()) { Petitions = petitions };
        if (petitions.Length != 0)
        {
            foreach (var item in items.EnumerateArray())
            {
                if (item.TryGetProperty("author_id", out var author) && author.ValueKind == JsonValueKind.String &&
                    author.TryGetGuid(out var id))
                    catalog.PetitionAuthors[item.GetProperty("id").GetGuid()] = id;
            }
        }

        return catalog;
    }

    // API требует Content-Length, поэтому размер тела должен быть известен до отправки.
    private static StringContent Body<T>(T payload) =>
        new(JsonSerializer.Serialize(payload, Json), Encoding.UTF8, "application/json");

    public async Task<Dictionary<Guid, SurveyVersion[]>> EligibleAsync(SurveyCatalog catalog, SurveyPlayer[] players)
    {
        var result = players.ToDictionary(p => p.UserId, _ => new List<SurveyVersion>());
        foreach (var forms in catalog.Forms.Chunk(100))
        {
            using var body = Body(new { players, survey_ids = forms.Select(f => f.Id) });
            using var response = await PostAsync("eligibility", body, "eligibility").ConfigureAwait(false);
            response.EnsureSuccessStatusCode();
            var bytes = await response.Content.ReadAsByteArrayAsync().ConfigureAwait(false);
            var batch = JsonSerializer.Deserialize<Eligibility>(bytes, Json) ?? throw new JsonException();
            var seen = new HashSet<Guid>();
            foreach (var player in batch.Players)
            {
                if (!seen.Add(player.UserId) || !result.TryGetValue(player.UserId, out var list))
                    throw new JsonException("Unexpected player");

                foreach (var version in player.Available)
                {
                    if (!forms.Any(f => f.Id == version.SurveyId && f.Revision == version.Revision))
                        throw new JsonException("Catalog changed");
                    list.Add(version);
                }
            }

            if (seen.Count != players.Length)
                throw new JsonException("Missing player");
        }

        return result.ToDictionary(p => p.Key, p => p.Value.ToArray());
    }

    public async Task<SurveyReceipt> SubmitAsync(Guid surveyId, SurveySubmission submission)
    {
        using var body = Body(submission);
        if (body.Headers.ContentLength > 262144)
            return new SurveyReceipt(SurveyResult.Invalid, []);

        using var response = await PostAsync($"{surveyId}/submissions", body, "submit").ConfigureAwait(false);
        if (response.StatusCode == HttpStatusCode.TooManyRequests)
            return new SurveyReceipt(SurveyResult.RateLimited, []);

        using var doc = JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync().ConfigureAwait(false));
        var root = doc.RootElement;
        if (response.IsSuccessStatusCode)
        {
            if (root.GetProperty("code").GetString() is not ("submitted" or "already_processed"))
                throw new JsonException("Invalid receipt");
            return new SurveyReceipt(SurveyResult.Success, []);
        }

        var detail = root.GetProperty("detail");
        if (detail.ValueKind == JsonValueKind.Object && response.StatusCode == HttpStatusCode.UnprocessableEntity)
        {
            var fields = detail.GetProperty("fields").EnumerateArray()
                .Where(f => f.ValueKind == JsonValueKind.String)
                .Select(f => f.GetString()!)
                .Where(f => submission.Answers.ContainsKey(f))
                .Take(30).ToArray();
            return new SurveyReceipt(SurveyResult.Invalid, fields);
        }

        var result = detail.GetString() switch
        {
            "already_submitted" => SurveyResult.AlreadySubmitted,
            "revision_mismatch" => SurveyResult.RevisionMismatch,
            "survey_closed" => SurveyResult.Closed,
            "insufficient_playtime" => SurveyResult.InsufficientPlaytime,
            _ => SurveyResult.Unavailable,
        };
        return new SurveyReceipt(result, []);
    }

    public async Task<PetitionChange> ChangePetitionAsync(Guid userId, long playtimeSeconds, PetitionRequestEvent request, string? ckey = null)
    {
        var path = request.Action switch
        {
            PetitionAction.Propose => "propose",
            PetitionAction.Sign => $"{request.Id}/sign",
            PetitionAction.Withdraw => $"{request.Id}/withdraw",
            _ => throw new ArgumentOutOfRangeException(nameof(request)),
        };
        var payload = request.Action == PetitionAction.Propose
            ? Body(new { userId, playtimeSeconds, ckey, request.Title, request.Description })
            : Body(new { userId, playtimeSeconds });
        using var response = await PostAsync("../petitions/" + path, payload, request.Action.ToString()).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
        {
            var error = response.StatusCode switch
            {
                HttpStatusCode.Conflict when request.Action == PetitionAction.Propose => SurveyResult.AlreadySubmitted,
                HttpStatusCode.NotFound or HttpStatusCode.Conflict => SurveyResult.Closed,
                HttpStatusCode.UnprocessableEntity => SurveyResult.Invalid,
                HttpStatusCode.Forbidden => SurveyResult.InsufficientPlaytime,
                _ => SurveyResult.Unavailable,
            };
            return new PetitionChange(error);
        }

        using var doc = JsonDocument.Parse(await response.Content.ReadAsByteArrayAsync().ConfigureAwait(false));
        if (request.Action == PetitionAction.Propose)
            return new PetitionChange(SurveyResult.Success, Id: doc.RootElement.GetProperty("id").GetGuid());

        return new PetitionChange(SurveyResult.Success, doc.RootElement.GetProperty("signatures").GetInt32());
    }

    public void Dispose()
    {
        _stop.Cancel();
        _client.Dispose();
        _stop.Dispose();
    }
}
