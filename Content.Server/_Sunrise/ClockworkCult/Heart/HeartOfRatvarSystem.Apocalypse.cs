using System.Linq;
using Content.Server._Sunrise.ClockworkCult.Ratvar;
using Content.Server._Sunrise.ClockworkCult.GameRule;
using Content.Server.GameTicking;
using Content.Shared._Sunrise.Audio;
using Content.Shared._Sunrise.ClockworkCult;
using Content.Shared._Sunrise.ClockworkCult.Components;
using Content.Shared.AlertLevel;
using Content.Server.Parallax;
using Content.Shared.Station.Components;
using Robust.Shared.Audio;
using Robust.Shared.Map;
using Robust.Shared.Player;

namespace Content.Server._Sunrise.ClockworkCult.Heart;

public sealed partial class HeartOfRatvarSystem
{
    [Dependency] private ParallaxSystem _parallax = default!;

    private const float AmbientReturnDurationSeconds = 4f;
    private const float MinimumFinalWaveDurationSeconds = 0.25f;
    private const float MaximumFinalWaveDurationSeconds = 19f;
    private const float FinalWaveTailDurationSeconds = 1.5f;

    private const float AmbientNormalVolume = -4f;
    private const float AmbientReturnVolume = -26f;
    private static readonly TimeSpan AmbientReturnUpdateInterval = TimeSpan.FromSeconds(0.15);

    private void BeginRatvarApocalypse(ClockworkCultRuleComponent rule, MapId mapId)
    {
        rule.ApocalypseOutcome = ClockworkApocalypseOutcome.None;
        rule.VictorySecured = false;
        rule.ApocalypseConversionStarted = false;
        rule.ApocalypseActive = true;
        rule.ApocalypseStartTime = _timing.CurTime;
        rule.ApocalypseStage = ClockworkApocalypseStage.Presence;
        rule.ApocalypseClimaxStartTime = TimeSpan.Zero;
        rule.ApocalypseMapId = mapId;
        StopApocalypseAmbient(rule);
        rule.ApocalypseAmbientStream = StartApocalypseAmbientStream(rule, rule.RatvarApocalypseLoopSound);
    }

    private void RestoreApocalypseEnvironment(ClockworkCultRuleComponent rule)
    {
        if (rule.ParallaxChanged)
            _parallax.Restore(rule.ApocalypseMapId, rule.ApocalypseParallax, rule.PreviousParallax);
        rule.ParallaxChanged = false;

        // Смена уровня вызывает событие синхронно. Сначала снимаем запись о владении блокировкой.
        var overrides = rule.ApocalypseAlertOverrides;
        foreach (var (uid, level) in overrides.ToArray())
        {
            overrides.Remove(uid);
            if (!TerminatingOrDeleted(uid) && TryComp<AlertLevelComponent>(uid, out var alert) &&
                alert.IsLevelLocked && alert.CurrentAlertLevel == rule.ApocalypseAlertLevel)
                _alertLevel.SetLevel((uid, alert), level, playSound: false, announce: false, force: true, locked: false);
        }
    }

    private void OnApocalypseAlertChanged(ref SunriseAlertLevelChangedEvent args)
    {
        var query = EntityQueryEnumerator<ClockworkCultRuleComponent>();
        while (query.MoveNext(out var rule))
        {
            rule.ApocalypseAlertOverrides.Remove(args.Station);
        }
    }

    private void OnRatvarConsumed(Entity<RatvarJusticiarComponent> ratvar, ref RatvarConsumedEvent args)
    {
        if (_gameTicker.RunLevel != GameRunLevel.InRound)
            return;

        var query = EntityQueryEnumerator<ClockworkCultRuleComponent, Content.Shared.GameTicking.Components.ActiveGameRuleComponent>();
        while (query.MoveNext(out var uid, out var rule, out _))
        {
            if (IsRitualUnavailable(uid) || !rule.ApocalypseActive || rule.Stage != ClockworkCultStage.HasRisen ||
                rule.ActiveRatvar != ratvar.Owner || !TryGetActiveRatvar(rule, out _))
                continue;

            rule.ActiveRatvar = null;
            CloseMarauderRole(ratvar.Owner);
            StopRatvarSpeech(ratvar.Owner);
            if (rule.VictorySecured || rule.ApocalypseStage >= ClockworkApocalypseStage.Wave)
                continue;

            rule.Stage = ClockworkCultStage.HasFallen;
            rule.ApocalypseOutcome = ClockworkApocalypseOutcome.Averted;
            rule.ApocalypseActive = false;
            rule.ApocalypseStage = ClockworkApocalypseStage.Finished;
            StopApocalypseAmbient(rule);
            RestoreApocalypseEnvironment(rule);
            RaiseNetworkEvent(new ClockworkApocalypseOverlayEvent(ClockworkWorldShaderPhase.None));
            DispatchCentCommAnnouncement(Loc.GetString("clockwork-apocalypse-threat-cleared-announcement"), Color.Gold, playDefaultJingle: true);
            _ruleSystem.NotifyCultists(Loc.GetString("clockwork-study-stage-fallen"));

            if (!_roundEnd.IsRoundEndRequested())
                _roundEnd.RequestRoundEnd(rule.PostAwakeningRoundEndDelay, checkCooldown: false, cantRecall: true);
            else
                _roundEnd.CantRecall = true;
        }
    }

    private EntityUid? StartApocalypseAmbientStream(ClockworkCultRuleComponent rule, SoundSpecifier sound)
    {
        if (rule.ApocalypseMapId != MapId.Nullspace)
        {
            var mapUid = _maps.GetMapOrInvalid(rule.ApocalypseMapId);
            if (mapUid.IsValid() && !TerminatingOrDeleted(mapUid))
            {
                var mapStream = _audio.PlayPvs(sound, mapUid);
                if (mapStream != null)
                {
                    _audio.SetMapAudio(mapStream);
                    Dirty(mapStream.Value.Entity, mapStream.Value.Component);
                    return mapStream.Value.Entity;
                }
            }
        }

        var fallback = _audio.PlayGlobal(sound, Filter.Broadcast(), true);
        if (fallback != null)
            Dirty(fallback.Value.Entity, fallback.Value.Component);
        return fallback?.Entity;
    }

    private void UpdateRatvarApocalypse(TimeSpan curTime)
    {
        if (_gameTicker.RunLevel == GameRunLevel.PreRoundLobby)
        {
            var cleanupQuery = EntityQueryEnumerator<ClockworkCultRuleComponent>();
            while (cleanupQuery.MoveNext(out _, out var cleanupRule))
            {
                if (cleanupRule.ApocalypseActive || cleanupRule.ApocalypseAmbientStream != null || cleanupRule.ApocalypseChargeStream != null)
                    CancelRitualSequence(cleanupRule);
            }
            return;
        }

        // В PostRound (после EndRound) сохраняем эмбиент и оверлей до самого рестарта раунда.
        if (_gameTicker.RunLevel != GameRunLevel.InRound)
            return;

        var query = EntityQueryEnumerator<ClockworkCultRuleComponent, Content.Shared.GameTicking.Components.ActiveGameRuleComponent>();
        while (query.MoveNext(out var ruleUid, out var rule, out _))
        {
            if (IsRitualUnavailable(ruleUid) || !rule.ApocalypseActive)
                continue;

            // Удаление и перенос на другую карту не являются игровым падением.
            if (rule.ApocalypseStage < ClockworkApocalypseStage.Wave && !TryGetActiveRatvar(rule, out _))
            {
                CancelRitualSequence(rule);
                rule.ActiveRatvar = null;
                rule.ApocalypseStage = ClockworkApocalypseStage.Finished;
                continue;
            }

            var elapsed = (float)(curTime - rule.ApocalypseStartTime).TotalSeconds;

            if (rule.ApocalypseStage == ClockworkApocalypseStage.Presence && elapsed >= rule.ApocalypseStage1Delay)
            {
                rule.ApocalypseStage = ClockworkApocalypseStage.Warning;
                DispatchCentCommAnnouncement(Loc.GetString("clockwork-apocalypse-stage-1-announcement"), Color.Gold, playDefaultJingle: true);
            }

            if (rule.ApocalypseStage == ClockworkApocalypseStage.Warning && elapsed >= rule.ApocalypseDeltaDelay)
            {
                rule.ApocalypseStage = ClockworkApocalypseStage.Delta;

                var alertQuery = EntityQueryEnumerator<AlertLevelComponent, StationDataComponent>();
                while (alertQuery.MoveNext(out var stationUid, out var alert, out var station))
                {
                    if (alert.IsLevelLocked || alert.CurrentAlertLevel == rule.ApocalypseAlertLevel ||
                        !HasGridOnMap(station, rule.ApocalypseMapId))
                        continue;

                    var previous = alert.CurrentAlertLevel;
                    _alertLevel.SetLevel((stationUid, alert), rule.ApocalypseAlertLevel, playSound: true, announce: false, force: true, locked: true);
                    if (alert.IsLevelLocked && alert.CurrentAlertLevel == rule.ApocalypseAlertLevel)
                        rule.ApocalypseAlertOverrides[stationUid] = previous;
                }

                DispatchCentCommAnnouncement(Loc.GetString("clockwork-apocalypse-stage-2-announcement"), Color.Red, playDefaultJingle: false);
            }

            // Общее затухание выполняется на клиенте; здесь завершаем эмбиент и зарядку по той же шкале.
            if (rule.ApocalypseStage <= ClockworkApocalypseStage.Delta && rule.ApocalypseClimaxDelay >= 5f)
            {
                var silenceDur = Math.Clamp(rule.ApocalypseSilenceDuration, 0f, rule.ApocalypseClimaxDelay * 0.25f);
                var silenceStart = rule.ApocalypseClimaxDelay - silenceDur;
                var chargeLead = Math.Clamp(rule.ApocalypseChargeLeadTime, silenceDur + 0.5f, rule.ApocalypseClimaxDelay * 0.5f);
                var chargeStart = rule.ApocalypseClimaxDelay - chargeLead;
                var audioState = BuildApocalypseAudioState(rule);

                if (elapsed >= chargeStart && elapsed < silenceStart && !rule.ApocalypseChargeStarted)
                {
                    rule.ApocalypseChargeStarted = true;
                    var charge = _audio.PlayGlobal(rule.ApocalypseChargeSound, Filter.Broadcast(), false);
                    if (charge != null)
                    {
                        var ignore = EnsureComp<IgnoreAudioModifiersComponent>(charge.Value.Entity);
                        Dirty(charge.Value.Entity, ignore);
                    }
                    rule.ApocalypseChargeStream = charge?.Entity;
                }

                if (curTime >= audioState.FadeEnd && rule.ApocalypseAmbientStream != null)
                {
                    rule.ApocalypseAmbientStream = _audio.Stop(rule.ApocalypseAmbientStream);
                }

                if (elapsed >= silenceStart && !rule.ApocalypseSilenceApplied)
                {
                    rule.ApocalypseSilenceApplied = true;
                    if (rule.ApocalypseAmbientStream != null)
                        rule.ApocalypseAmbientStream = _audio.Stop(rule.ApocalypseAmbientStream);
                    if (rule.ApocalypseChargeStream != null)
                        rule.ApocalypseChargeStream = _audio.Stop(rule.ApocalypseChargeStream);
                }
            }

            if (rule.ApocalypseStage == ClockworkApocalypseStage.Delta && elapsed >= rule.ApocalypseClimaxDelay)
            {
                rule.ApocalypseStage = ClockworkApocalypseStage.Climax;
                rule.ApocalypseClimaxStartTime = curTime;
                RaiseNetworkEvent(BuildCurrentShaderPhaseEvent(rule));
            }

            if (rule.ApocalypseStage >= ClockworkApocalypseStage.Climax && rule.ApocalypseStage < ClockworkApocalypseStage.Finished)
            {
                var climaxElapsed = (float)(curTime - rule.ApocalypseClimaxStartTime).TotalSeconds;

                if (rule.ApocalypseStage == ClockworkApocalypseStage.Climax && climaxElapsed >= rule.ApocalypseClimaxWaveOffset)
                {
                    if (!TryGetActiveRatvar(rule, out var ratvarXform))
                        continue;

                    var epicenter = _transform.ToMapCoordinates(ratvarXform.Coordinates);
                    var waveDuration = Math.Clamp(rule.ApocalypseClimaxDuration - rule.ApocalypseClimaxWaveOffset - FinalWaveTailDurationSeconds, MinimumFinalWaveDurationSeconds, MaximumFinalWaveDurationSeconds);
                    if (!_worldConversion.TryStartWaveFromPrototype(epicenter, rule.ConversionWave,
                            duration: waveDuration, replaceActive: true, globalStartSound: true))
                        continue;

                    rule.ApocalypseStage = ClockworkApocalypseStage.Wave;
                    rule.ApocalypseConversionStarted = true;
                    rule.VictorySecured = true;
                    if (rule.ActiveRatvar is { } activeRatvar)
                        CloseMarauderRole(activeRatvar);
                    if (rule.ApocalypseChargeStream != null)
                        rule.ApocalypseChargeStream = _audio.Stop(rule.ApocalypseChargeStream);
                }

                if (rule.ApocalypseStage >= ClockworkApocalypseStage.Wave && rule.ApocalypseClimaxDuration >= AmbientReturnDurationSeconds && climaxElapsed >= rule.ApocalypseAmbientReturnOffset)
                {
                    if (!rule.ApocalypseAmbientReturned)
                    {
                        rule.ApocalypseAmbientReturned = true;
                        if (!IsAudioStreamActive(rule.ApocalypseAmbientStream))
                            rule.ApocalypseAmbientStream = StartApocalypseAmbientStream(rule, rule.RatvarApocalypseReturnLoopSound);
                    }

                    if (IsAudioStreamActive(rule.ApocalypseAmbientStream) && curTime >= rule.NextApocalypseAudioUpdate)
                    {
                        rule.NextApocalypseAudioUpdate = curTime + AmbientReturnUpdateInterval;
                        var returnT = Math.Clamp((climaxElapsed - rule.ApocalypseAmbientReturnOffset) / AmbientReturnDurationSeconds, 0f, 1f);
                        _audio.SetVolume(rule.ApocalypseAmbientStream, MathHelper.Lerp(AmbientReturnVolume, AmbientNormalVolume, returnT));
                    }
                }

                if (rule.ApocalypseStage == ClockworkApocalypseStage.Wave && climaxElapsed >= rule.ApocalypseClimaxFlashOffset)
                {
                    rule.ApocalypseStage = ClockworkApocalypseStage.Flash;
                    _audio.PlayGlobal(rule.ApocalypsePowerOffSound, Filter.Broadcast(), false);
                    RaiseNetworkEvent(new ClockworkShaderImpulseEvent(1.0f, 0.45f));
                    RaiseNetworkEvent(new Content.Shared._Sunrise.Effects.SunriseCameraShakeEvent(0.55f, 1.6f));
                }

                if (rule.VictorySecured && climaxElapsed >= rule.ApocalypseClimaxDuration &&
                    (!rule.ApocalypseConversionStarted || !_worldConversion.HasPendingConversions))
                {
                    rule.ApocalypseStage = ClockworkApocalypseStage.Finished;
                    rule.ApocalypseOutcome = ClockworkApocalypseOutcome.Completed;
                    rule.ApocalypseActive = false;

                    // Сохраняем глобальный эмбиент и пост-апокалиптический шейдер на весь PostRound до рестарта.
                    if (!IsAudioStreamActive(rule.ApocalypseAmbientStream))
                        rule.ApocalypseAmbientStream = StartApocalypseAmbientStream(rule, rule.RatvarApocalypseLoopSound);
                    else
                        _audio.SetVolume(rule.ApocalypseAmbientStream, AmbientNormalVolume);

                    rule.ApocalypseConversionStarted = false;
                    RaiseNetworkEvent(BuildCurrentShaderPhaseEvent(rule));
                    _roundEnd.EndRound();
                }
            }
        }
    }

    private bool HasGridOnMap(StationDataComponent station, MapId map)
    {
        foreach (var grid in station.Grids)
        {
            if (!TerminatingOrDeleted(grid) && _xformQuery.TryComp(grid, out var xform) && xform.MapID == map)
                return true;
        }
        return false;
    }

    private bool TryGetActiveRatvar(ClockworkCultRuleComponent rule, out TransformComponent xform)
    {
        xform = default!;
        return rule.ActiveRatvar is { } uid && !IsRitualUnavailable(uid) &&
               _speechRatvarQuery.HasComp(uid) && rule.ApocalypseMapId != MapId.Nullspace &&
               _xformQuery.TryComp(uid, out xform!) && xform.MapID == rule.ApocalypseMapId;
    }
}
