using Content.Server._Sunrise.GameTicking.Events;
using Content.Server._Sunrise.Storyteller.Components;
using Content.Server.GameTicking.Presets;
using Content.Server.StationEvents.Components;
using Content.Shared._Sunrise.Storyteller.Prototypes;
using Prometheus;
using Robust.Shared.Prototypes;

// ReSharper disable once CheckNamespace
namespace Content.Server.GameTicking.Rules;

public sealed partial class SecretRuleSystem
{
    private readonly Counter _sunriseSecretPresetSelectedCounter = Metrics.CreateCounter(
        "secret_preset_selected",
        "Amount of times each preset was selected in secret mode",
        new CounterConfiguration
        {
            LabelNames = ["preset"]
        });

    /// <summary>
    /// Учитывает выбранный Secret-режим в метриках и сообщает о нём остальным системам.
    /// </summary>
    private void TrackSunriseSecretPreset(GamePresetPrototype preset)
    {
        _sunriseSecretPresetSelectedCounter.WithLabels(preset.ID).Inc();

        var ev = new SecretPresetSelectedEvent(preset.ID);
        RaiseLocalEvent(ref ev);
    }

    /// <summary>
    /// Берёт в кредит стоимость выбранного Secret-режима из <see cref="StorytellerRuleComponent.MajorThreatBudget"/> активного Рассказчика.
    /// </summary>
    private void ApplySunriseStorytellerCredit(GamePresetPrototype preset)
    {
        var creditCost = 0f;

        if (ProtoMan.TryIndex<StorytellerMetadataPrototype>(preset.ID, out var presetMeta) &&
            presetMeta.ThreatType == StorytellerThreatType.MajorAntag)
        {
            creditCost = presetMeta.ThreatCost;
        }
        else
        {
            foreach (var rule in preset.Rules)
            {
                if (ProtoMan.TryIndex<StorytellerMetadataPrototype>(rule.Id, out var ruleMeta) &&
                    ruleMeta.ThreatType == StorytellerThreatType.MajorAntag)
                {
                    creditCost += ruleMeta.ThreatCost;
                }
            }
        }

        if (creditCost <= 0f)
            return;

        var query = EntityQueryEnumerator<StorytellerRuleComponent>();
        while (query.MoveNext(out _, out var storyteller))
        {
            storyteller.MajorThreatBudget -= creditCost;
            Log.Info($"Applied Storyteller major threat budget credit -{creditCost} for secret preset {preset.ID} (remaining: {storyteller.MajorThreatBudget:F1})");
        }
    }

    private bool CanPickSunrisePreset(GamePresetPrototype? preset, int players, string ruleComponentName)
    {
        return GameTicker.IsPresetEligible(preset, players, ruleComponentName);
    }

    /// <summary>
    /// При активном Рассказчике пропускает ванильные планировщики событий, чтобы не дублировать события.
    /// </summary>
    private bool ShouldSkipSunriseRule(EntProtoId rule)
    {
        if (Count<StorytellerRuleComponent>() == 0)
            return false;

        if (!ProtoMan.TryIndex(rule, out var proto))
            return false;

        return proto.TryComp<BasicStationEventSchedulerComponent>(out _, Factory) ||
               proto.TryComp<RampingStationEventSchedulerComponent>(out _, Factory);
    }
}
