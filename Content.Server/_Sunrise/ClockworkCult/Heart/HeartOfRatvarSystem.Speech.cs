using Content.Server._Sunrise.ClockworkCult.GameRule;
using Content.Server.GameTicking;
using Content.Shared._Sunrise.ClockworkCult;
using Content.Shared._Sunrise.ClockworkCult.Components;
using Robust.Shared.Localization;
using Robust.Shared.Random;

namespace Content.Server._Sunrise.ClockworkCult.Heart;

public sealed partial class HeartOfRatvarSystem
{
    [Dependency] private EntityQuery<RatvarJusticiarComponent> _speechRatvarQuery = default!;

    private void InitializeSpeech()
    {
        SubscribeLocalEvent<RatvarJusticiarComponent, ComponentShutdown>(OnSpeakingRatvarShutdown);
        SubscribeLocalEvent<GameRunLevelChangedEvent>(OnSpeechRunLevelChanged);
    }

    private void StartRatvarSpeech(EntityUid ratvar)
    {
        if (!_speechRatvarQuery.TryComp(ratvar, out var speech))
            return;

        EnsureComp<ActiveRatvarSpeechComponent>(ratvar);
        speech.LastSpeechIndex = -1;
        speech.NextSpeechTime = _timing.CurTime + speech.FirstSpeechDelay;
    }

    private void UpdateRatvarSpeech(TimeSpan now)
    {
        var query = EntityQueryEnumerator<ActiveRatvarSpeechComponent, RatvarJusticiarComponent>();
        while (query.MoveNext(out var ratvar, out _, out var speech))
        {
            if (_gameTicker.RunLevel != GameRunLevel.InRound || IsRitualUnavailable(ratvar))
            {
                StopRatvarSpeech(ratvar);
                continue;
            }

            if (Paused(ratvar))
                continue;

            var rule = _ruleSystem.GetRitualRule(ratvar: ratvar);
            if (rule != null && !TryGetActiveRatvar(rule, out _))
            {
                StopRatvarSpeech(ratvar);
                continue;
            }

            if (speech.AwakeningAnnouncementTime is { } awakening && now >= awakening)
            {
                speech.AwakeningAnnouncementTime = null;
                if (!speech.AwakeningRequiresRule ||
                    rule is { Stage: ClockworkCultStage.HasRisen } && rule.ActiveRatvar == ratvar)
                {
                    DispatchRatvarSpeech("clockwork-ratvar-has-risen-announcement", rule);
                }
            }

            if (rule?.Stage != ClockworkCultStage.HasRisen || rule.ActiveRatvar != ratvar ||
                speech.SpeechLines.Count == 0)
            {
                if (speech.AwakeningAnnouncementTime != null)
                    continue;
                StopRatvarSpeech(ratvar);
                continue;
            }

            if (speech.NextSpeechTime is not { } next || now < next)
                continue;

            var previous = speech.LastSpeechIndex;
            var skipPrevious = speech.SpeechLines.Count > 1 && previous >= 0 && previous < speech.SpeechLines.Count;
            var index = _random.Next(speech.SpeechLines.Count - (skipPrevious ? 1 : 0));
            if (skipPrevious && index >= previous)
                index++;

            speech.LastSpeechIndex = index;
            // После задержки отсчитываем новый интервал от текущего тика.
            var interval = _random.NextFloat((float) speech.SpeechMinInterval.TotalSeconds, (float) speech.SpeechMaxInterval.TotalSeconds);
            speech.NextSpeechTime = now + TimeSpan.FromSeconds(interval);
            DispatchRatvarSpeech(speech.SpeechLines[index], rule);
        }
    }

    private void ScheduleRatvarAwakeningAnnouncement(EntityUid ratvar, ClockworkCultRuleComponent? rule, TimeSpan delay)
    {
        if (!_speechRatvarQuery.TryComp(ratvar, out var speech))
            return;

        EnsureComp<ActiveRatvarSpeechComponent>(ratvar);
        speech.AwakeningAnnouncementTime = _timing.CurTime + delay;
        speech.AwakeningRequiresRule = rule != null;
    }

    private void DispatchRatvarSpeech(LocId line, ClockworkCultRuleComponent? rule)
    {
        _chat.DispatchGlobalAnnouncement(Loc.GetString(line),
            sender: Loc.GetString("clockwork-ratvar-has-risen-sender"),
            playDefault: false,
            announceVoice: rule?.RatvarAnnounceVoice ?? ClockworkCultRuleComponent.DefaultRatvarAnnounceVoice,
            colorOverride: Color.Gold,
            globalTts: true,
            ttsVolumeModifier: rule?.TtsVolumeModifier ?? 3.0f,
            ttsEffect: rule?.RatvarSpeechEffect ?? ClockworkCultRuleComponent.DefaultRatvarSpeechEffect);
    }

    private void StopRatvarSpeech()
    {
        var query = AllEntityQuery<ActiveRatvarSpeechComponent>();
        while (query.MoveNext(out var uid, out _))
            StopRatvarSpeech(uid);
    }

    private void StopRatvarSpeech(EntityUid ratvar)
    {
        if (_speechRatvarQuery.TryComp(ratvar, out var speech))
        {
            speech.NextSpeechTime = null;
            speech.AwakeningAnnouncementTime = null;
        }
        if (!TerminatingOrDeleted(ratvar))
            RemCompDeferred<ActiveRatvarSpeechComponent>(ratvar);
    }

    private void OnSpeakingRatvarShutdown(Entity<RatvarJusticiarComponent> ent, ref ComponentShutdown args)
    {
        ent.Comp.NextSpeechTime = null;
        StopRatvarSpeech(ent.Owner);
    }

    private void OnSpeechRunLevelChanged(GameRunLevelChangedEvent args)
    {
        if (args.New != GameRunLevel.InRound)
            StopRatvarSpeech();
    }
}
