using Content.Server._Sunrise.ClockworkCult.GameRule;
using Content.Shared._Sunrise.ClockworkCult;
using Content.Shared._Sunrise.ClockworkCult.Components;
using Robust.Shared.Player;

namespace Content.Server._Sunrise.ClockworkCult.Heart;

public sealed partial class HeartOfRatvarSystem
{
    // Длительная фаза присутствия после завершения финала.
    private const float CompletedPresenceDurationSeconds = 3600f;

    private void OnPlayerAttachedForShader(PlayerAttachedEvent args)
    {
        var ev = BuildCurrentShaderPhaseEvent();
        RaiseNetworkEvent(ev, args.Player);
    }

    /// <summary>
    /// Строит единый снимок текущей фазы для переходов ритуала и подключающихся игроков.
    /// </summary>
    public ClockworkApocalypseOverlayEvent BuildCurrentShaderPhaseEvent(ClockworkCultRuleComponent? rule = null)
    {
        var curTime = _timing.CurTime;
        rule ??= _ruleSystem.GetRule();
        if (rule != null && rule.Stage == ClockworkCultStage.HasRisen && rule.ApocalypseOutcome != ClockworkApocalypseOutcome.None)
        {
            return rule.ApocalypseOutcome == ClockworkApocalypseOutcome.Completed
                ? new ClockworkApocalypseOverlayEvent(ClockworkWorldShaderPhase.Presence, 0f, CompletedPresenceDurationSeconds, rule.ApocalypseClimaxFlashOffset)
                : new ClockworkApocalypseOverlayEvent(ClockworkWorldShaderPhase.None);
        }

        if (rule != null && rule.ApocalypseActive)
        {
            if (rule.ApocalypseStage >= ClockworkApocalypseStage.Climax && rule.ApocalypseStage < ClockworkApocalypseStage.Finished)
            {
                var climaxElapsed = Math.Max(0f, (float)(curTime - rule.ApocalypseClimaxStartTime).TotalSeconds);
                var audioState = BuildApocalypseAudioState(rule);
                return new ClockworkApocalypseOverlayEvent(
                    ClockworkWorldShaderPhase.Climax,
                    climaxElapsed,
                    rule.ApocalypseClimaxDuration,
                    rule.ApocalypseClimaxFlashOffset,
                    audio: curTime < audioState.End ? audioState : null);
            }

            if (rule.ApocalypseStage >= ClockworkApocalypseStage.Presence && rule.ApocalypseStage <= ClockworkApocalypseStage.Delta)
            {
                var elapsed = Math.Max(0f, (float)(curTime - rule.ApocalypseStartTime).TotalSeconds);
                return new ClockworkApocalypseOverlayEvent(
                    ClockworkWorldShaderPhase.Presence,
                    elapsed,
                    rule.ApocalypseClimaxDelay,
                    rule.ApocalypseClimaxFlashOffset,
                    audio: BuildApocalypseAudioState(rule));
            }
        }

        if (rule == null)
            return new ClockworkApocalypseOverlayEvent(ClockworkWorldShaderPhase.None);

        var arkQuery = EntityQueryEnumerator<ArkOfClockworkJusticarComponent>();
        while (arkQuery.MoveNext(out var arkUid, out var ark))
        {
            if (IsRitualUnavailable(arkUid) || rule.ActiveArk != arkUid || ark.Disrupting || ark.SummonComplete)
                continue;

            if (ark.Breaching)
            {
                var elapsed = Math.Max(0f, (float)(curTime - ark.BreachStartTime).TotalSeconds);
                return new ClockworkApocalypseOverlayEvent(
                    ClockworkWorldShaderPhase.Impending,
                    elapsed,
                    (float)ark.BreachDuration.TotalSeconds,
                    breaching: true);
            }

            if (ark.ActivationStage >= ClockworkArkStage.Opening)
            {
                var totalStage3 = Math.Max(1f, (float)(ark.CountdownEnd - ark.OpeningStartTime).TotalSeconds);
                var remaining = Math.Max(0f, (float)(ark.CountdownEnd - curTime).TotalSeconds);
                var elapsed = Math.Max(0f, totalStage3 - remaining);
                return new ClockworkApocalypseOverlayEvent(
                    ClockworkWorldShaderPhase.Impending,
                    elapsed,
                    totalStage3,
                    breaching: false);
            }
        }

        return new ClockworkApocalypseOverlayEvent(ClockworkWorldShaderPhase.None);
    }

    private static ClockworkApocalypseAudioState BuildApocalypseAudioState(ClockworkCultRuleComponent rule)
    {
        return ClockworkApocalypseAudioState.Create(
            rule.ApocalypseStartTime,
            rule.ApocalypseClimaxDelay,
            rule.ApocalypseAmbientFadeLeadTime,
            rule.ApocalypseAmbientFadeEndLeadTime,
            rule.ApocalypseSilenceDuration,
            rule.ApocalypseAudioRestoreDelay,
            rule.ApocalypseAudioRestoreDuration,
            rule.ApocalypseClimaxWaveOffset);
    }
}
