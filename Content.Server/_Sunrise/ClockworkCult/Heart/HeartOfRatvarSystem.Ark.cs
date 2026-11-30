using Content.Server._Sunrise.ClockworkCult.GameRule;
using Content.Server.Explosion.EntitySystems;
using Content.Shared._Sunrise.ClockworkCult;
using Content.Shared._Sunrise.ClockworkCult.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.Destructible;
using Content.Shared.Examine;
using Content.Shared.Explosion.EntitySystems;
using Content.Shared.Popups;
using Robust.Shared.Audio;
using Robust.Shared.Map.Components;
using Robust.Shared.Player;

namespace Content.Server._Sunrise.ClockworkCult.Heart;

public sealed partial class HeartOfRatvarSystem
{
    private void InitializeArk()
    {
        SubscribeLocalEvent<ArkOfClockworkJusticarComponent, ExaminedEvent>(OnArkExamined);
        SubscribeLocalEvent<ArkOfClockworkJusticarComponent, BeforeDamageChangedEvent>(OnArkBeforeDamageChanged);
        SubscribeLocalEvent<ArkOfClockworkJusticarComponent, DestructionAttemptEvent>(OnArkDestructionAttempt);
        SubscribeLocalEvent<ArkOfClockworkJusticarComponent, ComponentShutdown>(OnArkShutdown);
        SubscribeLocalEvent<RatvarJusticiarComponent, MapInitEvent>(OnRatvarMapInit);
        SubscribeLocalEvent<PlayerAttachedEvent>(OnPlayerAttachedForShader);
    }

    /// <summary>
    /// Запускает активацию Ковчега Правосудия из Сердца с помощью Странного осколка.
    /// </summary>
    public bool TryActivateArkWithShard(Entity<HeartOfRatvarComponent> heart, EntityUid shard, EntityUid user)
    {
        if (!CanActivateArkWithShard(heart, shard, user))
            return false;

        DoActivateArkWithShard(heart, shard);
        return true;
    }

    /// <summary>
    /// Проверяет условия запуска Ковчега Правосудия Странным осколком.
    /// </summary>
    public bool CanActivateArkWithShard(Entity<HeartOfRatvarComponent> heart, EntityUid shard, EntityUid user, bool quiet = false)
    {
        if (IsRitualUnavailable(heart.Owner) || IsRitualUnavailable(shard) || IsRitualUnavailable(user))
            return false;

        if (!_cultistQuery.HasComponent(user))
            return false;

        if (!_shardQuery.HasComponent(shard) || heart.Comp.Summoning)
            return false;

        if (heart.Comp.TotalCurses > 0)
        {
            if (!quiet)
                _popup.PopupEntity(Loc.GetString("clockwork-cannot-summon-seals-active"), heart.Owner, user, PopupType.MediumCaution);
            return false;
        }

        var rule = _ruleSystem.GetRule();
        if (rule == null || rule.Stage != ClockworkCultStage.NeedsSummoning || HasActiveArk(rule))
        {
            if (!quiet)
                _popup.PopupEntity(Loc.GetString("clockwork-heart-summon-too-early"), heart.Owner, user, PopupType.MediumCaution);
            return false;
        }

        if (rule.ClockworkPower < heart.Comp.SummonArkPowerCost)
        {
            if (!quiet)
                _popup.PopupEntity(Loc.GetString("clockwork-heart-summon-no-power", ("cost", heart.Comp.SummonArkPowerCost)), heart.Owner, user, PopupType.MediumCaution);
            return false;
        }

        return true;
    }

    private void DoActivateArkWithShard(Entity<HeartOfRatvarComponent> heart, EntityUid shard)
    {
        var rule = _ruleSystem.GetRule();
        if (rule == null)
            return;

        QueueDel(shard);
        _ruleSystem.AdjustClockworkPower(-heart.Comp.SummonArkPowerCost, rule);
        heart.Comp.Summoning = true;

        if (_xformQuery.TryGetComponent(heart.Owner, out var heartXform))
            TransformHeartToArk((heart.Owner, heart.Comp, heartXform));
    }

    /// <summary>
    /// Превращает Сердце Ратвара в активный Ковчег Правосудия и запускает обратный отсчёт.
    /// </summary>
    public void TransformHeartToArk(Entity<HeartOfRatvarComponent, TransformComponent> ent)
    {
        var (heartUid, heartComp, heartXform) = ent;
        if (IsRitualUnavailable(heartUid))
            return;

        StopHeartSounds(heartComp);
        var coords = heartXform.Coordinates;
        var arkProto = heartComp.ArkPrototype;
        QueueDel(heartUid);

        var curTime = _timing.CurTime;
        var ark = Spawn(arkProto, coords);
        var arkComp = EnsureComp<ArkOfClockworkJusticarComponent>(ark);
        arkComp.CountdownEnd = curTime + arkComp.CountdownDuration;
        arkComp.NextPulse = curTime + arkComp.PulseInterval;
        arkComp.NextEffectTick = curTime + arkComp.EffectTickInterval;
        arkComp.ActivationStage = ClockworkArkStage.Invocation;
        Dirty(ark, arkComp);

        var rule = _ruleSystem.GetRule();
        if (rule != null)
        {
            rule.ActiveHeart = null;
            rule.ActiveArk = ark;
            rule.Stage = ClockworkCultStage.SummoningArk;
        }

        var location = GetLocationOrUnknown(coords);
        var arkAnnouncement = Loc.GetString("clockwork-ark-summoning-started-announcement", ("location", location));
        DispatchCentCommAnnouncement(arkAnnouncement, Color.Orange, playDefaultJingle: false);

        _audio.PlayGlobal(arkComp.ArkInvokeSound, Filter.Broadcast(), false);
        StartArkStageLoopSound((ark, arkComp), arkComp.ArkStage1LoopSound);
        _ruleSystem.NotifyCultists(Loc.GetString("clockwork-summoning-ritual-begun"));
    }

    private void UpdateArks(TimeSpan curTime)
    {
        var arkQuery = EntityQueryEnumerator<ArkOfClockworkJusticarComponent, TransformComponent>();
        while (arkQuery.MoveNext(out var arkUid, out var ark, out var arkXform))
        {
            if (Paused(arkUid) || IsRitualUnavailable(arkUid) || ark.SummonComplete)
                continue;

            if (ark.Disrupting)
            {
                if (!ark.DisruptionFinished && curTime >= ark.DisruptionExplosionTime)
                    FinishArkDisruption((arkUid, ark, arkXform));
                continue;
            }

            if (ark.Breaching)
            {
                if (!ark.SpawnEffectSpawned && (ark.BreachEndTime - curTime) <= ark.SpawnEffectLeadTime)
                {
                    ark.SpawnEffectSpawned = true;
                    Spawn(ark.RatvarSpawnEffectPrototype, arkXform.Coordinates);
                    DispatchArkImpulse(ark.DisruptionImpulse);
                }

                if (curTime >= ark.BreachEndTime)
                    CompleteRatvarAwakening((arkUid, ark, arkXform));
                continue;
            }

            if (curTime >= ark.NextEffectTick)
            {
                ark.NextEffectTick = curTime + ark.EffectTickInterval;
                _powerPulse.QueuePower(ark.PowerPerTick);
                DismantleWallsAroundArk((arkUid, ark, arkXform));
            }

            if (curTime >= ark.NextPulse)
            {
                ark.NextPulse = curTime + ark.PulseInterval;

                HealCultistsInRange(arkXform.Coordinates, ark.PulseRange, ark.BasicPulseHealDamage);

                _worldConversion.ConvertArea(arkXform.Coordinates, ark.PulseRange, ark.ConversionMap);
                if (!IsAudioStreamActive(ark.PulseAudioStream))
                    ark.PulseAudioStream = _audio.PlayPvs(ark.HeartBeatSound, arkUid, ark.HeartBeatSound.Params.WithMaxDistance(ark.HeartBeatSound.Params.MaxDistance + ark.PulseRange))?.Entity;
            }

            var remaining = ark.CountdownEnd - curTime;
            if (remaining <= TimeSpan.Zero)
            {
                BeginArkBreach((arkUid, ark));
                continue;
            }

            var totalSeconds = Math.Max(0.01, ark.CountdownDuration.TotalSeconds);
            var progress = (totalSeconds - remaining.TotalSeconds) / totalSeconds;

            if (ark.ActivationStage < ClockworkArkStage.Opening && progress >= ark.Stage3ProgressThreshold)
            {
                EnterArkStage3((arkUid, ark));
            }
            else if (ark.ActivationStage < ClockworkArkStage.Charging && progress >= ark.Stage2ProgressThreshold)
            {
                EnterArkStage2((arkUid, ark));
            }
        }
    }

    private void EnterArkStage2(Entity<ArkOfClockworkJusticarComponent> ent)
    {
        var (arkUid, ark) = ent;
        ark.ActivationStage = ClockworkArkStage.Charging;
        Dirty(arkUid, ark);

        var stage2Msg = Loc.GetString("clockwork-ark-stage-2-announcement");
        DispatchCentCommAnnouncement(stage2Msg, Color.Orange, playDefaultJingle: false);

        StartArkStageLoopSound((arkUid, ark), ark.ArkStage2LoopSound);

        _pointLight.SetRadius(arkUid, ark.ChargingLightRadius);
        _pointLight.SetEnergy(arkUid, ark.ChargingLightEnergy);
    }

    private void EnterArkStage3(Entity<ArkOfClockworkJusticarComponent> ent)
    {
        var (arkUid, ark) = ent;
        ark.ActivationStage = ClockworkArkStage.Opening;
        ark.OpeningStartTime = _timing.CurTime;
        Dirty(arkUid, ark);

        var stage3Msg = Loc.GetString("clockwork-ark-stage-3-announcement");
        DispatchCentCommAnnouncement(stage3Msg, Color.Red, playDefaultJingle: false);

        StartArkStageLoopSound((arkUid, ark), ark.ArkStage3LoopSound);

        _pointLight.SetRadius(arkUid, ark.OpeningLightRadius);
        _pointLight.SetEnergy(arkUid, ark.OpeningLightEnergy);

        RaiseNetworkEvent(BuildCurrentShaderPhaseEvent());
    }

    /// <summary>
    /// Разбирает обычные разрушаемые стены в радиусе <see cref="ArkOfClockworkJusticarComponent.WallDismantleRadius"/>,
    /// не затрагивая неразрушимые стены (без Damageable/Destructible или в Godmode).
    /// </summary>
    private void DismantleWallsAroundArk(Entity<ArkOfClockworkJusticarComponent, TransformComponent> ent)
    {
        var (arkUid, ark, arkXform) = ent;
        if (arkXform.GridUid is not { } gridUid || !_gridQuery.TryGetComponent(gridUid, out var grid))
            return;

        _wallDismantleBuffer.Clear();
        var centerTile = _maps.CoordinatesToTile(gridUid, grid, arkXform.Coordinates);
        var radius = Math.Max(0, ark.WallDismantleRadius);

        for (var dx = -radius; dx <= radius; dx++)
        {
            for (var dy = -radius; dy <= radius; dy++)
            {
                var indices = centerTile + new Vector2i(dx, dy);
                var tileRef = _maps.GetTileRef(gridUid, grid, indices);
                if (tileRef.Tile.IsEmpty)
                    continue;

                // Не разбираем внешние стены обшивки на границе с космосом, чтобы не вызывать разгерметизацию.
                if (IsExteriorWallTile(gridUid, grid, indices))
                    continue;

                var anchored = _maps.GetAnchoredEntities(gridUid, grid, indices);
                while (anchored.MoveNext(out var anchoredNullable))
                {
                    if (anchoredNullable is not { } anchoredUid)
                        continue;

                    if (anchoredUid == arkUid || TerminatingOrDeleted(anchoredUid) || EntityManager.IsQueuedForDeletion(anchoredUid))
                        continue;

                    if (!_wallQuery.HasComponent(anchoredUid) ||
                        !_destructibleQuery.HasComponent(anchoredUid) ||
                        !_damageableQuery.HasComponent(anchoredUid) ||
                        _godmodeQuery.HasComponent(anchoredUid))
                    {
                        continue;
                    }

                    if (HasComp<ClockworkCultWallComponent>(anchoredUid))
                        continue;

                    _wallDismantleBuffer.Add(anchoredUid);
                }
            }
        }

        foreach (var wall in _wallDismantleBuffer)
        {
            if (TerminatingOrDeleted(wall) || EntityManager.IsQueuedForDeletion(wall))
                continue;

            if (_xformQuery.TryGetComponent(wall, out var wallXform))
                Spawn(ark.WallDismantleEffect, wallXform.Coordinates);

            QueueDel(wall);
        }
    }

    private bool IsExteriorWallTile(EntityUid gridUid, MapGridComponent grid, Vector2i indices)
    {
        ReadOnlySpan<Vector2i> dirs =
        [
            new Vector2i(-1, 0),
            new Vector2i(1, 0),
            new Vector2i(0, -1),
            new Vector2i(0, 1),
        ];

        foreach (var dir in dirs)
        {
            var neighbor = _maps.GetTileRef(gridUid, grid, indices + dir);
            if (neighbor.Tile.IsEmpty)
                return true;

            var tileDef = (Content.Shared.Maps.ContentTileDefinition)_tileDefMan[neighbor.Tile.TypeId];
            if (tileDef.MapAtmosphere)
                return true;
        }

        return false;
    }

    private void OnArkExamined(Entity<ArkOfClockworkJusticarComponent> ent, ref ExaminedEvent args)
    {
        var isCultOrGhost = _cultistQuery.HasComponent(args.Examiner) || _ghostQuery.HasComponent(args.Examiner);
        string key;

        if (ent.Comp.Disrupting)
        {
            key = isCultOrGhost ? "clockwork-ark-examine-disrupting-cult" : "clockwork-ark-examine-disrupting-crew";
        }
        else if (ent.Comp.Breaching)
        {
            key = isCultOrGhost ? "clockwork-ark-examine-breaching-cult" : "clockwork-ark-examine-breaching-crew";
        }
        else
        {
            var stage = ent.Comp.ActivationStage;
            key = stage switch
            {
                ClockworkArkStage.Invocation => isCultOrGhost ? "clockwork-ark-examine-stage-1-cult" : "clockwork-ark-examine-stage-1-crew",
                ClockworkArkStage.Charging => isCultOrGhost ? "clockwork-ark-examine-stage-2-cult" : "clockwork-ark-examine-stage-2-crew",
                _ => isCultOrGhost ? "clockwork-ark-examine-stage-3-cult" : "clockwork-ark-examine-stage-3-crew",
            };
        }

        args.PushMarkup(Loc.GetString(key));
    }

    private void OnArkBeforeDamageChanged(Entity<ArkOfClockworkJusticarComponent> ent, ref BeforeDamageChangedEvent args)
    {
        if (ent.Comp.Breaching || ent.Comp.Disrupting || ent.Comp.SummonComplete)
            args.Cancelled = true;
    }

    private void OnArkDestructionAttempt(Entity<ArkOfClockworkJusticarComponent> ent, ref DestructionAttemptEvent args)
    {
        // Отменяем мгновенное разрушение, чтобы перевести Ковчег в фазу срыва.
        args.Cancel();

        if (ent.Comp.Breaching || ent.Comp.Disrupting || ent.Comp.SummonComplete)
            return;

        BeginArkDisruption(ent);
    }

    private void BeginArkDisruption(Entity<ArkOfClockworkJusticarComponent> ent)
    {
        var (uid, ark) = ent;
        ark.Disrupting = true;
        ark.DisruptionExplosionTime = _timing.CurTime + ark.DisruptionDelay;
        Dirty(uid, ark);

        StopArkSounds(ark);
        _audio.PlayGlobal(ark.DisruptedSound, Filter.Broadcast(), false);
        _popup.PopupEntity(Loc.GetString("clockwork-ark-disrupting-warning"), uid, PopupType.LargeCaution);

        _pointLight.SetRadius(uid, ark.DisruptedLightRadius);
        _pointLight.SetEnergy(uid, ark.DisruptedLightEnergy);
        _pointLight.SetColor(uid, Color.OrangeRed);

        RaiseNetworkEvent(BuildCurrentShaderPhaseEvent());
    }

    private void FinishArkDisruption(Entity<ArkOfClockworkJusticarComponent, TransformComponent> ent)
    {
        var (uid, ark, xform) = ent;
        ark.DisruptionFinished = true;
        StopArkSounds(ark);

        _explosion.QueueExplosion(
            _transform.ToMapCoordinates(xform.Coordinates),
            ark.DisruptionExplosionPrototype,
            totalIntensity: ark.DisruptionExplosionIntensity,
            slope: ark.DisruptionExplosionSlope,
            maxTileIntensity: ark.DisruptionExplosionMaxTileIntensity,
            cause: uid);

        var disruptedMsg = Loc.GetString("clockwork-ark-disrupted-announcement");
        DispatchCentCommAnnouncement(disruptedMsg, Color.Red, playDefaultJingle: false);

        RollbackLostRitual(uid);
        QueueDel(uid);
    }

    private void BeginArkBreach(Entity<ArkOfClockworkJusticarComponent> ent)
    {
        var (uid, ark) = ent;
        var curTime = _timing.CurTime;

        ark.Breaching = true;
        ark.ActivationStage = ClockworkArkStage.Opening;
        ark.BreachStartTime = curTime;
        ark.BreachEndTime = curTime + ark.BreachDuration;
        Dirty(uid, ark);

        StopArkSounds(ark);
        ark.BreachAudioStream = _audio.PlayGlobal(ark.RatvarRisesSound, Filter.Broadcast(), false)?.Entity;

        _pointLight.SetRadius(uid, ark.BreachLightRadius);
        _pointLight.SetEnergy(uid, ark.BreachLightEnergy);
        _pointLight.SetColor(uid, Color.Gold);

        DispatchArkImpulse(ark.BreachImpulse);
        RaiseNetworkEvent(BuildCurrentShaderPhaseEvent());
    }

    private void CompleteRatvarAwakening(Entity<ArkOfClockworkJusticarComponent, TransformComponent> ent)
    {
        var (uid, ark, xform) = ent;
        ark.SummonComplete = true;
        ark.Breaching = false;
        Dirty(uid, ark);

        // Не обрываем финальную музыку прорыва (ratvar_rises.ogg) — отвязываем поток перед остановкой звуков стадий.
        ark.BreachAudioStream = null;
        StopArkSounds(ark);

        var coords = xform.Coordinates;
        if (!ark.SpawnEffectSpawned)
        {
            ark.SpawnEffectSpawned = true;
            Spawn(ark.RatvarSpawnEffectPrototype, coords);
        }

        var rule = _ruleSystem.GetRule();
        var risenMsg = Loc.GetString("clockwork-ratvar-has-risen-announcement");
        _audio.PlayGlobal(ark.RatvarRevealSound, Filter.Broadcast(), false);
        _audio.PlayGlobal(ark.RatvarAwakeningThemeSound, Filter.Broadcast(), false);
        DispatchArkImpulse(ark.AwakeningImpulse);
        _chat.DispatchGlobalAnnouncement(
            risenMsg,
            sender: Loc.GetString("clockwork-ratvar-has-risen-sender"),
            playDefault: false,
            announceVoice: rule?.RatvarAnnounceVoice ?? Content.Server._Sunrise.ClockworkCult.GameRule.ClockworkCultRuleComponent.DefaultRatvarAnnounceVoice,
            globalTts: true,
            ttsVolumeModifier: rule?.TtsVolumeModifier ?? 1.2f,
            colorOverride: Color.Gold);

        SwitchMapParallaxToRatvar(xform.MapID, rule?.ApocalypseParallax ?? Content.Server._Sunrise.ClockworkCult.GameRule.ClockworkCultRuleComponent.DefaultApocalypseParallax);

        _worldConversion.ConvertArea(coords, ark.AwakeningConversionRadius, ark.ConversionMap);
        var ratvarUid = Spawn(ark.RatvarPrototype, coords);
        QueueDel(uid);

        if (rule != null)
        {
            rule.ActiveArk = null;
            rule.ActiveHeart = null;
            rule.ActiveRatvar = ratvarUid;
            rule.Stage = ClockworkCultStage.HasRisen;
            BeginRatvarApocalypse(rule, xform.MapID);
            _ruleSystem.NotifyCultists(Loc.GetString("clockwork-study-stage-5"));

            RaiseNetworkEvent(BuildCurrentShaderPhaseEvent());
        }
        else
        {
            RaiseNetworkEvent(BuildCurrentShaderPhaseEvent());
            _roundEnd.EndRound();
        }
    }

    private void DispatchCentCommAnnouncement(string message, Color color, bool playDefaultJingle)
    {
        var sender = Loc.GetString("clockwork-centcomm-paranormal-announcer");
        if (playDefaultJingle)
        {
            _chat.DispatchGlobalAnnouncement(
                message,
                sender: sender,
                playDefault: true,
                playTts: true,
                colorOverride: color);
            return;
        }

        _chat.DispatchGlobalAnnouncement(
            message,
            sender: sender,
            playDefault: false,
            playTts: false,
            colorOverride: color);
        _announcementSpeaker.DispatchAnnouncementToAllStations(message, announcementSound: null);
    }

    private void DispatchArkImpulse(Content.Shared._Sunrise.ClockworkCult.Effects.ClockworkRitualImpulseProfile profile)
    {
        RaiseNetworkEvent(new ClockworkCameraShakeEvent(profile.CameraAmplitude, profile.CameraDurationSeconds));
        if (profile.ShaderIntensity > 0f)
            RaiseNetworkEvent(new ClockworkShaderImpulseEvent(profile.ShaderIntensity, profile.ShaderDurationSeconds));
    }

    private void StartArkStageLoopSound(Entity<ArkOfClockworkJusticarComponent> ark, SoundSpecifier sound)
    {
        if (ark.Comp.StageAudioStream != null)
            ark.Comp.StageAudioStream = _audio.Stop(ark.Comp.StageAudioStream);

        var stream = _audio.PlayGlobal(sound, Filter.Broadcast(), true);
        ark.Comp.StageAudioStream = stream?.Entity;
    }

    private void StopArkSounds(ArkOfClockworkJusticarComponent ark)
    {
        if (ark.StageAudioStream != null)
            ark.StageAudioStream = _audio.Stop(ark.StageAudioStream);

        if (ark.PulseAudioStream != null)
            ark.PulseAudioStream = _audio.Stop(ark.PulseAudioStream);

        if (ark.BreachAudioStream != null)
            ark.BreachAudioStream = _audio.Stop(ark.BreachAudioStream);
    }

    private void OnArkShutdown(Entity<ArkOfClockworkJusticarComponent> ent, ref ComponentShutdown args)
    {
        StopArkSounds(ent.Comp);

        RollbackLostRitual(ent.Owner);
    }
}
