using System.Numerics;
using Content.Server._Sunrise.ClockworkCult.GameRule;
using Content.Server.GameTicking;
using Content.Shared._Sunrise.ClockworkCult;
using Content.Shared._Sunrise.ClockworkCult.Components;
using Content.Shared.AlertLevel;
using Content.Shared.Parallax;
using Content.Shared.Station.Components;
using Robust.Shared.Audio;
using Robust.Shared.Map;
using Robust.Shared.Player;

namespace Content.Server._Sunrise.ClockworkCult.Heart;

public sealed partial class HeartOfRatvarSystem
{
    private const float AmbientReturnDurationSeconds = 4f;
    private const float MinimumFinalWaveDurationSeconds = 0.25f;
    private const float MaximumFinalWaveDurationSeconds = 19f;
    private const float FinalWaveTailDurationSeconds = 1.5f;

    private const float AmbientNormalVolume = -4f;
    private const float AmbientFadedVolume = -45f;
    private const float AmbientReturnVolume = -26f;
    private static readonly TimeSpan AmbientFadeUpdateInterval = TimeSpan.FromSeconds(0.12);
    private static readonly TimeSpan AmbientReturnUpdateInterval = TimeSpan.FromSeconds(0.15);

    private void BeginRatvarApocalypse(ClockworkCultRuleComponent rule, MapId mapId)
    {
        rule.ApocalypseOutcome = ClockworkApocalypseOutcome.None;
        rule.ApocalypseConversionStarted = false;
        rule.ApocalypseActive = true;
        rule.ApocalypseStartTime = _timing.CurTime;
        rule.ApocalypseStage = ClockworkApocalypseStage.Presence;
        rule.ApocalypseClimaxStartTime = TimeSpan.Zero;
        rule.ApocalypseMapId = mapId;
        StopApocalypseAmbient(rule);
        rule.ApocalypseAmbientStream = StartApocalypseAmbientStream(rule, rule.RatvarApocalypseLoopSound);
    }

    private void SwitchMapParallaxToRatvar(MapId mapId, string parallaxId)
    {
        var mainMapUid = _maps.GetMapOrInvalid(mapId);
        if (mainMapUid.IsValid() && !TerminatingOrDeleted(mainMapUid))
        {
            var parallax = EnsureComp<ParallaxComponent>(mainMapUid);
            parallax.Parallax = parallaxId;
            Dirty(mainMapUid, parallax);
        }

        var stationQuery = EntityQueryEnumerator<StationDataComponent>();
        while (stationQuery.MoveNext(out _, out var stationData))
        {
            foreach (var gridUid in stationData.Grids)
            {
                if (!_xformQuery.TryGetComponent(gridUid, out var gridXform))
                    continue;

                var stationMapUid = _maps.GetMapOrInvalid(gridXform.MapID);
                if (!stationMapUid.IsValid() || TerminatingOrDeleted(stationMapUid))
                    continue;

                var parallax = EnsureComp<ParallaxComponent>(stationMapUid);
                if (parallax.Parallax != parallaxId)
                {
                    parallax.Parallax = parallaxId;
                    Dirty(stationMapUid, parallax);
                }
            }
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

            var elapsed = (float)(curTime - rule.ApocalypseStartTime).TotalSeconds;

            if (rule.ApocalypseStage == ClockworkApocalypseStage.Presence && elapsed >= rule.ApocalypseStage1Delay)
            {
                rule.ApocalypseStage = ClockworkApocalypseStage.Warning;
                DispatchCentCommAnnouncement(Loc.GetString("clockwork-apocalypse-stage-1-announcement"), Color.Gold, playDefaultJingle: true);
            }

            if (rule.ApocalypseStage == ClockworkApocalypseStage.Warning && elapsed >= rule.ApocalypseDeltaDelay)
            {
                rule.ApocalypseStage = ClockworkApocalypseStage.Delta;

                var alertQuery = EntityQueryEnumerator<AlertLevelComponent>();
                while (alertQuery.MoveNext(out var stationUid, out var alertComp))
                {
                    _alertLevel.SetLevel((stationUid, alertComp), rule.ApocalypseAlertLevel, playSound: true, announce: false, force: true, locked: true);
                }

                DispatchCentCommAnnouncement(Loc.GetString("clockwork-apocalypse-stage-2-announcement"), Color.Red, playDefaultJingle: false);
            }

            // Звуковая драматургия перед волной: зарядка, затухание эмбиента и пауза тишины.
            if (rule.ApocalypseStage <= ClockworkApocalypseStage.Delta && rule.ApocalypseClimaxDelay >= 5f)
            {
                var silenceDur = Math.Clamp(rule.ApocalypseSilenceDuration, 0f, rule.ApocalypseClimaxDelay * 0.25f);
                var silenceStart = rule.ApocalypseClimaxDelay - silenceDur;
                var chargeLead = Math.Clamp(rule.ApocalypseChargeLeadTime, silenceDur + 0.5f, rule.ApocalypseClimaxDelay * 0.5f);
                var chargeStart = rule.ApocalypseClimaxDelay - chargeLead;
                var fadeLead = Math.Clamp(rule.ApocalypseAmbientFadeLeadTime, silenceDur + 0.5f, rule.ApocalypseClimaxDelay * 0.5f);
                var fadeStart = rule.ApocalypseClimaxDelay - fadeLead;
                var fadeEndLead = Math.Clamp(rule.ApocalypseAmbientFadeEndLeadTime, silenceDur, Math.Max(silenceDur, fadeLead - 0.1f));
                var fadeEnd = rule.ApocalypseClimaxDelay - fadeEndLead;

                if (elapsed >= chargeStart && elapsed < silenceStart && !rule.ApocalypseChargeStarted)
                {
                    rule.ApocalypseChargeStarted = true;
                    rule.ApocalypseChargeStream = _audio.PlayGlobal(rule.ApocalypseChargeSound, Filter.Broadcast(), false)?.Entity;
                }

                if (elapsed >= fadeStart && elapsed < fadeEnd)
                {
                    if (curTime >= rule.NextApocalypseAudioUpdate)
                    {
                        rule.NextApocalypseAudioUpdate = curTime + AmbientFadeUpdateInterval;
                        var u = Math.Clamp((elapsed - fadeStart) / Math.Max(0.1f, fadeEnd - fadeStart), 0f, 1f);

                        if (IsAudioStreamActive(rule.ApocalypseAmbientStream))
                            _audio.SetVolume(rule.ApocalypseAmbientStream, MathHelper.Lerp(AmbientNormalVolume, AmbientFadedVolume, u));
                    }
                }
                else if (elapsed >= fadeEnd && rule.ApocalypseAmbientStream != null)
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
                if (!TryGetActiveRatvar(rule, out _, out _))
                {
                    rule.ApocalypseActive = false;
                    rule.ApocalypseStage = ClockworkApocalypseStage.Finished;
                    rule.ApocalypseOutcome = ClockworkApocalypseOutcome.Averted;
                    rule.ActiveRatvar = null;
                    StopApocalypseAmbient(rule);

                    DispatchCentCommAnnouncement(Loc.GetString("clockwork-apocalypse-threat-cleared-announcement"), Color.Gold, playDefaultJingle: true);
                    RaiseNetworkEvent(BuildCurrentShaderPhaseEvent());

                    if (!_roundEnd.IsRoundEndRequested())
                        _roundEnd.RequestRoundEnd(rule.PostAwakeningRoundEndDelay, checkCooldown: false, cantRecall: true);

                    continue;
                }

                rule.ApocalypseStage = ClockworkApocalypseStage.Climax;
                rule.ApocalypseClimaxStartTime = curTime;
                RaiseNetworkEvent(BuildCurrentShaderPhaseEvent());
            }

            if (rule.ApocalypseStage >= ClockworkApocalypseStage.Climax && rule.ApocalypseStage < ClockworkApocalypseStage.Finished)
            {
                var climaxElapsed = (float)(curTime - rule.ApocalypseClimaxStartTime).TotalSeconds;

                if (rule.ApocalypseStage == ClockworkApocalypseStage.Climax && climaxElapsed >= rule.ApocalypseClimaxWaveOffset)
                {
                    rule.ApocalypseStage = ClockworkApocalypseStage.Wave;

                    if (rule.ApocalypseChargeStream != null)
                        rule.ApocalypseChargeStream = _audio.Stop(rule.ApocalypseChargeStream);

                    _audio.PlayGlobal(rule.ApocalypseWaveBlastSound, Filter.Broadcast(), false);
                    RaiseNetworkEvent(new ClockworkShaderImpulseEvent(1.0f, 0.75f));
                    RaiseNetworkEvent(new ClockworkCameraShakeEvent(0.75f, 2.4f));

                    var waveMapId = MapId.Nullspace;
                    var waveEpicenter = Vector2.Zero;
                    if (TryGetActiveRatvar(rule, out _, out var ratvarXform))
                    {
                        var ratvarMapCoords = _transform.ToMapCoordinates(ratvarXform.Coordinates);
                        waveMapId = ratvarMapCoords.MapId;
                        waveEpicenter = ratvarMapCoords.Position;
                    }
                    else
                    {
                        var stationQuery = EntityQueryEnumerator<StationDataComponent>();
                        while (stationQuery.MoveNext(out _, out var stationData))
                        {
                            foreach (var gridUid in stationData.Grids)
                            {
                                if (_xformQuery.TryGetComponent(gridUid, out var gridXform))
                                {
                                    var gridMapCoords = _transform.ToMapCoordinates(gridXform.Coordinates);
                                    waveMapId = gridMapCoords.MapId;
                                    waveEpicenter = gridMapCoords.Position;
                                    break;
                                }
                            }

                            if (waveMapId != MapId.Nullspace)
                                break;
                        }
                    }

                    if (waveMapId != MapId.Nullspace)
                    {
                        var waveDuration = Math.Clamp(rule.ApocalypseClimaxDuration - rule.ApocalypseClimaxWaveOffset - FinalWaveTailDurationSeconds, MinimumFinalWaveDurationSeconds, MaximumFinalWaveDurationSeconds);
                        rule.ApocalypseConversionStarted = true;
                        _worldConversion.StartStationConversionWave(
                            waveMapId,
                            waveEpicenter,
                            rule.ConversionMap,
                            waveDuration,
                            applyEntityEffects: true);
                    }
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
                    RaiseNetworkEvent(new ClockworkCameraShakeEvent(0.55f, 1.6f));
                }

                if (climaxElapsed >= rule.ApocalypseClimaxDuration &&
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
                    RaiseNetworkEvent(BuildCurrentShaderPhaseEvent());
                    _roundEnd.EndRound();
                }
            }
        }
    }

    private bool TryGetActiveRatvar(ClockworkCultRuleComponent rule, out EntityUid ratvarUid, out TransformComponent xform)
    {
        if (rule.ActiveRatvar is { } tracked &&
            !TerminatingOrDeleted(tracked) &&
            !EntityManager.IsQueuedForDeletion(tracked) &&
            _xformQuery.TryGetComponent(tracked, out var trackedXform))
        {
            ratvarUid = tracked;
            xform = trackedXform;
            return true;
        }

        var query = EntityQueryEnumerator<RatvarJusticiarComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out _, out var foundXform))
        {
            if (TerminatingOrDeleted(uid) || EntityManager.IsQueuedForDeletion(uid))
                continue;

            rule.ActiveRatvar = uid;
            ratvarUid = uid;
            xform = foundXform;
            return true;
        }

        ratvarUid = default;
        xform = default!;
        return false;
    }
}
