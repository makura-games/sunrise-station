using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using Content.Server._Sunrise.StationMetrics;
using Content.Server._Sunrise.Storyteller.Components;
using Content.Shared._Sunrise.Storyteller.Prototypes;
using Content.Shared._Sunrise.SunriseCCVars;
using Content.Shared.CCVar;
using Robust.Shared.Prototypes;
using System.Linq;

namespace Content.Server._Sunrise.Storyteller.Systems;

public sealed partial class StorytellerSystem
{
    private readonly HttpClient _httpClient = new()
    {
        Timeout = TimeSpan.FromSeconds(8) // moderate timeout so we don't hold resources
    };

    private readonly System.Collections.Concurrent.ConcurrentQueue<Action> _pendingMainThreadActions = new();

    private void InitializeAI()
    {
        // Any specific AI setup can go here
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        // Safely drain background task callbacks on the main loop thread
        while (_pendingMainThreadActions.TryDequeue(out var action))
        {
            try
            {
                action();
            }
            catch (Exception ex)
            {
                Log.Error($"Error executing storyteller main-thread callback: {ex}");
            }
        }
    }

    private void RequestAiEventRecommendation(Entity<StorytellerRuleComponent> entity, StationMetricsSnapshot metrics)
    {
        var url = _cfg.GetCVar(SunriseCCVars.StorytellerAiUrl);
        if (string.IsNullOrWhiteSpace(url))
        {
            ExecuteHeuristicStoryteller(entity, metrics);
            return;
        }

        var payload = new AiRequestPayload
        {
            RoundDurationSeconds = GameTicker.RoundDuration().TotalSeconds,
            TotalPlayers = metrics.TotalPlayers,
            AlivePlayers = metrics.AliveCount,
            DeadPlayers = metrics.DeadCount,
            GhostPlayers = metrics.GhostCount,
            SecurityCount = metrics.SecurityCount,
            CargoBalance = metrics.CargoBalance,
            SciencePoints = metrics.SciencePoints,
            CrewStress = entity.Comp.CrewStress,
            ThreatBudget = entity.Comp.ThreatBudget,
            MajorThreatBudget = entity.Comp.MajorThreatBudget,
            PacingState = entity.Comp.PacingState.ToString(),
            RecentEvents = entity.Comp.EventHistory.Skip(Math.Max(0, entity.Comp.EventHistory.Count - 10)).ToList(),

            AtmosphereUnsafeRatio = metrics.AtmosphereUnsafeRatio,
            PowerGridDeficitRatio = metrics.PowerGridDeficitRatio,
            CrewWeaponCount = metrics.CrewWeaponCount,
            ActiveAntagonistCount = metrics.ActiveAntagonistCount,
            ActiveErtCount = metrics.ActiveErtCount,
            SingularityActive = metrics.SingularityActive,
            SingularityContained = metrics.SingularityContained,
            TeslaActive = metrics.TeslaActive,
            TeslaContained = metrics.TeslaContained,
            ResearchStorytellerScore = metrics.ResearchStorytellerScore,
            UnlockedTechnologyCount = metrics.UnlockedTechnologyCount,
            TotalTechnologyCount = metrics.TotalTechnologyCount,
            MaxResearchStorytellerScore = metrics.MaxResearchStorytellerScore,
            StationStrength = metrics.StationStrength,
            CrewRosterCount = metrics.CrewRosterCount,
            MaterialStrengthScore = metrics.MaterialStrengthScore,
            CrewDistribution = metrics.CrewDistribution,
            PlayerJoinRate = metrics.PlayerJoinRate,
            PlayerLeaveRate = metrics.PlayerLeaveRate,
            AvailableGhostRoles = metrics.AvailableGhostRoles
        };

        // Fire off request entirely on ThreadPool to ensure game thread is never blocked
        Task.Run(async () =>
        {
            try
            {
                var jsonPayload = JsonSerializer.Serialize(payload);
                using var content = new StringContent(jsonPayload, Encoding.UTF8, "application/json");

                using var response = await _httpClient.PostAsync(url, content);
                if (response.IsSuccessStatusCode)
                {
                    var responseBody = await response.Content.ReadAsStringAsync();
                    var decision = JsonSerializer.Deserialize<AiDecision>(responseBody);

                    if (decision != null)
                    {
                        _pendingMainThreadActions.Enqueue(() => ApplyAiDecision(entity, decision));
                        return;
                    }
                }

                // If API returned a non-success status, fallback to heuristic
                Log.Warning($"Storyteller AI API returned non-success code: {response.StatusCode}. Falling back to heuristic.");
                _pendingMainThreadActions.Enqueue(() => ApplyAiDecision(entity, null));
            }
            catch (Exception ex)
            {
                Log.Warning($"Storyteller AI API call failed: {ex.Message}. Falling back to heuristic.");
                _pendingMainThreadActions.Enqueue(() => ApplyAiDecision(entity, null));
            }
        });
    }

    private void ApplyAiDecision(Entity<StorytellerRuleComponent> entity, AiDecision? decision)
    {
        if (TerminatingOrDeleted(entity.Owner) || !GameTicker.IsGameRuleActive(entity.Owner) ||
            _roundEnd.IsRoundEndRequested() || !_cfg.GetCVar(CCVars.EventsEnabled))
            return;

        var comp = entity.Comp;
        var metrics = RefreshCrewStress(comp);

        if (decision == null || !_cfg.GetCVar(SunriseCCVars.StorytellerAiEnabled))
        {
            ExecuteHeuristicStoryteller(entity, metrics);
            return;
        }

        if (!string.IsNullOrEmpty(decision.Message))
            Log.Info($"AI Storyteller Message: {decision.Message}");

        // Проверяем рекомендацию до поправок ИИ, чтобы ими нельзя было оплатить недоступное событие.
        if (!string.IsNullOrWhiteSpace(decision.SpawnEvent))
        {
            if (!ProtoMan.TryIndex<StorytellerMetadataPrototype>(decision.SpawnEvent, out var metadata) ||
                !TryGetEventPrototype(metadata, out var proto) ||
                !CanRecommendEvent(comp, metrics, proto, metadata))
                return;

            TriggerEvent(entity, proto, metadata);
        }

        if (decision.AdjustStress is { } stress)
            comp.CrewStress = Math.Clamp(comp.CrewStress + stress, 0f, 100f);

        if (decision.AdjustBudget is { } budget)
        {
            ProtoMan.TryIndex<StorytellerTypePrototype>(comp.StorytellerType.ToString(), out var type);
            var max = comp.MaxThreatBudget * (type?.MaxBudgetModifier ?? 1f);
            comp.ThreatBudget = Math.Clamp(comp.ThreatBudget + budget, 0f, max);
            // Нулевая поправка не должна списывать долг за стартовый Secret.
            comp.MajorThreatBudget = Math.Clamp(comp.MajorThreatBudget + budget, MathF.Min(0f, comp.MajorThreatBudget), max);
        }
    }

    internal bool CanRecommendEvent(StorytellerRuleComponent comp, in StationMetricsSnapshot metrics,
        EntityPrototype proto, StorytellerMetadataPrototype metadata)
    {
        if (!IsGlobalCooldownReady(comp) ||
            metadata.ThreatType == StorytellerThreatType.MajorAntag && !IsMajorCooldownReady(comp) ||
            metadata.ThreatType == StorytellerThreatType.MajorCalm && !IsMajorCalmReady(comp))
            return false;

        ProtoMan.TryIndex<StorytellerTypePrototype>(comp.StorytellerType.ToString(), out var type);
        return GetRejection(comp, metrics, type, proto, metadata) == StorytellerEventRejection.None;
    }

    private sealed class AiRequestPayload
    {
        public double RoundDurationSeconds { get; set; }
        public int TotalPlayers { get; set; }
        public int AlivePlayers { get; set; }
        public int DeadPlayers { get; set; }
        public int GhostPlayers { get; set; }
        public int SecurityCount { get; set; }
        public int CargoBalance { get; set; }
        public int SciencePoints { get; set; }
        public float CrewStress { get; set; }
        public float ThreatBudget { get; set; }
        public float MajorThreatBudget { get; set; }
        public string PacingState { get; set; } = string.Empty;
        public List<string> RecentEvents { get; set; } = new();

        public float AtmosphereUnsafeRatio { get; set; }
        public float PowerGridDeficitRatio { get; set; }
        public int CrewWeaponCount { get; set; }
        public int ActiveAntagonistCount { get; set; }
        public int ActiveErtCount { get; set; }
        public bool SingularityActive { get; set; }
        public bool SingularityContained { get; set; }
        public bool TeslaActive { get; set; }
        public bool TeslaContained { get; set; }
        public float ResearchStorytellerScore { get; set; }
        public int UnlockedTechnologyCount { get; set; }
        public int TotalTechnologyCount { get; set; }
        public float MaxResearchStorytellerScore { get; set; }
        public float StationStrength { get; set; }
        public int CrewRosterCount { get; set; }
        public float MaterialStrengthScore { get; set; }
        public IReadOnlyDictionary<string, int> CrewDistribution { get; set; } = new Dictionary<string, int>();
        public float PlayerJoinRate { get; set; }
        public float PlayerLeaveRate { get; set; }
        public int AvailableGhostRoles { get; set; }
    }

    private sealed class AiDecision
    {
        public string? SpawnEvent { get; set; }
        public float? AdjustBudget { get; set; }
        public float? AdjustStress { get; set; }
        public string? Message { get; set; }
    }
}
