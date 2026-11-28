using System.Numerics;
using Content.Server._Sunrise.ClockworkCult.GameRule;
using Content.Server.Explosion.EntitySystems;
using Content.Server.GameTicking;
using Content.Shared._Sunrise.ClockworkCult;
using Content.Shared._Sunrise.ClockworkCult.Components;
using Content.Shared.AlertLevel;
using Content.Shared.Chat;
using Content.Shared.Damage.Systems;
using Content.Shared.Destructible;
using Content.Shared.Examine;
using Content.Shared.Humanoid;
using Content.Shared.Maps;
using Content.Shared.Mobs.Components;
using Content.Shared.Parallax;
using Content.Shared.Popups;
using Content.Shared.Station.Components;
using Robust.Shared.Audio;
using Robust.Shared.Map;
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

    private void OnRatvarMapInit(Entity<RatvarJusticiarComponent> ent, ref MapInitEvent args)
    {
        var curTime = _timing.CurTime;
        if (ent.Comp.NextConsume == TimeSpan.Zero)
            ent.Comp.NextConsume = curTime + ent.Comp.ConsumeInterval;

        if (ent.Comp.NextConversion == TimeSpan.Zero)
            ent.Comp.NextConversion = curTime + ent.Comp.ConversionInterval;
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
        Dirty(heart.Owner, heart.Comp);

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
        arkComp.ActivationStage = 1;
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

        _audio.PlayGlobal(ArkInvokeSound, Filter.Broadcast(), false);
        StartArkStageLoopSound((ark, arkComp), ArkStage1LoopSound);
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
                    RaiseNetworkEvent(new ClockworkCameraShakeEvent(0.44f, 2.4f));
                }

                if (curTime >= ark.BreachEndTime)
                    CompleteRatvarAwakening((arkUid, ark, arkXform));
                continue;
            }

            if (curTime >= ark.NextEffectTick)
            {
                ark.NextEffectTick = curTime + ark.EffectTickInterval;
                _ruleSystem.AdjustClockworkPower(ark.PowerPerTick);
                DismantleWallsAroundArk((arkUid, ark, arkXform));
            }

            if (curTime >= ark.NextPulse)
            {
                ark.NextPulse = curTime + ark.PulseInterval;

                var cultists = EntityQueryEnumerator<ClockworkCultistComponent, TransformComponent>();
                while (cultists.MoveNext(out var cultistUid, out _, out var cultistXform))
                {
                    if (_mobStateQuery.TryGetComponent(cultistUid, out var mobState) && !_mobState.IsAlive(cultistUid, mobState))
                        continue;

                    if (_transform.InRange(cultistXform.Coordinates, arkXform.Coordinates, ark.PulseRange))
                        _damageable.TryChangeDamage(cultistUid, BasicPulseHealDamage, true);
                }

                _worldConversion.ConvertArea(arkXform.Coordinates, ark.PulseRange, "ClockworkWorldConversion");
                if (!IsAudioStreamActive(ark.PulseAudioStream))
                    ark.PulseAudioStream = _audio.PlayPvs(HeartBeatSound, arkUid, AudioParams.Default.WithMaxDistance(7f + ark.PulseRange))?.Entity;
            }

            var remaining = ark.CountdownEnd - curTime;
            if (remaining <= TimeSpan.Zero)
            {
                BeginArkBreach((arkUid, ark));
                continue;
            }

            var totalSeconds = Math.Max(0.01, ark.CountdownDuration.TotalSeconds);
            var progress = (totalSeconds - remaining.TotalSeconds) / totalSeconds;

            if (ark.ActivationStage < 3 && progress >= ark.Stage3ProgressThreshold)
            {
                EnterArkStage3((arkUid, ark));
            }
            else if (ark.ActivationStage < 2 && progress >= ark.Stage2ProgressThreshold)
            {
                EnterArkStage2((arkUid, ark));
            }
        }
    }

    private void EnterArkStage2(Entity<ArkOfClockworkJusticarComponent> ent)
    {
        var (arkUid, ark) = ent;
        ark.ActivationStage = 2;
        Dirty(arkUid, ark);

        var stage2Msg = Loc.GetString("clockwork-ark-stage-2-announcement");
        DispatchCentCommAnnouncement(stage2Msg, Color.Orange, playDefaultJingle: false);

        StartArkStageLoopSound((arkUid, ark), ArkStage2LoopSound);

        _pointLight.SetRadius(arkUid, 10f);
        _pointLight.SetEnergy(arkUid, 4.5f);
    }

    private void EnterArkStage3(Entity<ArkOfClockworkJusticarComponent> ent)
    {
        var (arkUid, ark) = ent;
        ark.ActivationStage = 3;
        Dirty(arkUid, ark);

        var stage3Msg = Loc.GetString("clockwork-ark-stage-3-announcement");
        DispatchCentCommAnnouncement(stage3Msg, Color.Red, playDefaultJingle: false);

        StartArkStageLoopSound((arkUid, ark), ArkStage3LoopSound);

        _pointLight.SetRadius(arkUid, 14f);
        _pointLight.SetEnergy(arkUid, 6.0f);

        var remaining = Math.Max(1f, (float)(ark.CountdownEnd - _timing.CurTime).TotalSeconds);
        RaiseNetworkEvent(new ClockworkApocalypseOverlayEvent(ClockworkWorldShaderPhase.Impending, 0f, remaining, breaching: false));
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

                    var protoId = MetaData(anchoredUid).EntityPrototype?.ID;
                    if (protoId is "WallClock" or "WallClockReinforced" or "WallBrass" or "WallClockFalse")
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
                Spawn("SunriseEffectClockworkSteam", wallXform.Coordinates);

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
            var stage = Math.Clamp(ent.Comp.ActivationStage, 1, 3);
            key = stage switch
            {
                1 => isCultOrGhost ? "clockwork-ark-examine-stage-1-cult" : "clockwork-ark-examine-stage-1-crew",
                2 => isCultOrGhost ? "clockwork-ark-examine-stage-2-cult" : "clockwork-ark-examine-stage-2-crew",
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
        _audio.PlayGlobal(DisruptedSound, Filter.Broadcast(), false);
        _popup.PopupEntity(Loc.GetString("clockwork-ark-disrupting-warning"), uid, PopupType.LargeCaution);

        _pointLight.SetRadius(uid, 12f);
        _pointLight.SetEnergy(uid, 7.0f);
        _pointLight.SetColor(uid, Color.OrangeRed);

        RaiseNetworkEvent(new ClockworkApocalypseOverlayEvent(ClockworkWorldShaderPhase.None));
    }

    private void FinishArkDisruption(Entity<ArkOfClockworkJusticarComponent, TransformComponent> ent)
    {
        var (uid, ark, xform) = ent;
        ark.DisruptionFinished = true;
        StopArkSounds(ark);

        _explosion.QueueExplosion(
            _transform.ToMapCoordinates(xform.Coordinates),
            ExplosionSystem.DefaultExplosionPrototypeId,
            totalIntensity: 200,
            slope: 3,
            maxTileIntensity: 10,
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
        ark.ActivationStage = 3;
        ark.BreachStartTime = curTime;
        ark.BreachEndTime = curTime + ark.BreachDuration;
        Dirty(uid, ark);

        StopArkSounds(ark);
        ark.BreachAudioStream = _audio.PlayGlobal(RatvarRisesSound, Filter.Broadcast(), false)?.Entity;

        _pointLight.SetRadius(uid, 18f);
        _pointLight.SetEnergy(uid, 8.5f);
        _pointLight.SetColor(uid, Color.Gold);

        RaiseNetworkEvent(new ClockworkCameraShakeEvent(0.28f, 1.8f));
        RaiseNetworkEvent(new ClockworkApocalypseOverlayEvent(
            ClockworkWorldShaderPhase.Impending,
            0f,
            (float)ark.BreachDuration.TotalSeconds,
            breaching: true));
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
        _audio.PlayGlobal(RatvarRevealSound, Filter.Broadcast(), false);
        _audio.PlayGlobal(RatvarAwakeningThemeSound, Filter.Broadcast(), false);
        RaiseNetworkEvent(new ClockworkCameraShakeEvent(0.65f, 2.4f));
        RaiseNetworkEvent(new ClockworkShaderImpulseEvent(1.0f, 0.85f));
        _chat.DispatchGlobalAnnouncement(
            risenMsg,
            sender: Loc.GetString("clockwork-ratvar-has-risen-sender"),
            playDefault: false,
            playTts: false,
            colorOverride: Color.Gold);
        _tts.PlayGlobalTts(risenMsg, rule?.RatvarAnnounceVoice ?? "Sentrybot", volumeModifier: 1.2f);

        SwitchMapParallaxToRatvar(xform.MapID, rule?.ApocalypseParallax ?? "ClockworkRatvar");

        _worldConversion.ConvertArea(coords, ark.AwakeningConversionRadius, "ClockworkWorldConversion");
        var ratvarUid = Spawn(ark.RatvarPrototype, coords);
        QueueDel(uid);

        var ev = new ClockworkRatvarSummonedEvent(coords);
        RaiseLocalEvent(ref ev);

        if (rule != null)
        {
            rule.ActiveArk = null;
            rule.ActiveHeart = null;
            rule.ActiveRatvar = ratvarUid;
            rule.Stage = ClockworkCultStage.HasRisen;
            rule.ApocalypseOutcome = ClockworkApocalypseOutcome.None;
            rule.ApocalypseConversionStarted = false;
            rule.ApocalypseActive = true;
            rule.ApocalypseStartTime = _timing.CurTime;
            rule.ApocalypseStage = 1;
            rule.ApocalypseClimaxStartTime = TimeSpan.Zero;
            rule.ApocalypseMapId = xform.MapID;
            StopApocalypseAmbient(rule);
            rule.ApocalypseAmbientStream = StartApocalypseAmbientStream(rule, RatvarApocalypseLoopSound);
            _ruleSystem.NotifyCultists(Loc.GetString("clockwork-study-stage-5"));

            RaiseNetworkEvent(new ClockworkApocalypseOverlayEvent(
                ClockworkWorldShaderPhase.Presence,
                0f,
                rule.ApocalypseClimaxDelay,
                rule.ApocalypseClimaxFlashOffset));
        }
        else
        {
            RaiseNetworkEvent(new ClockworkApocalypseOverlayEvent(ClockworkWorldShaderPhase.None));
            _roundEnd.EndRound();
        }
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

            if (rule.ApocalypseStage == 1 && elapsed >= rule.ApocalypseStage1Delay)
            {
                rule.ApocalypseStage = 2;
                DispatchCentCommAnnouncement(Loc.GetString("clockwork-apocalypse-stage-1-announcement"), Color.Gold, playDefaultJingle: true);
            }

            if (rule.ApocalypseStage == 2 && elapsed >= rule.ApocalypseDeltaDelay)
            {
                rule.ApocalypseStage = 3;

                var alertQuery = EntityQueryEnumerator<AlertLevelComponent>();
                while (alertQuery.MoveNext(out var stationUid, out var alertComp))
                {
                    _alertLevel.SetLevel((stationUid, alertComp), rule.ApocalypseAlertLevel, playSound: true, announce: false, force: true, locked: true);
                }

                DispatchCentCommAnnouncement(Loc.GetString("clockwork-apocalypse-stage-2-announcement"), Color.Red, playDefaultJingle: false);
            }

            // Звуковая драматургия перед волной: зарядка, затухание эмбиента и пауза тишины.
            if (rule.ApocalypseStage <= 3 && rule.ApocalypseClimaxDelay >= 5f)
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
                    rule.ApocalypseChargeStream = _audio.PlayGlobal(ApocalypseChargeSound, Filter.Broadcast(), false)?.Entity;
                }

                if (elapsed >= fadeStart && elapsed < fadeEnd)
                {
                    if (curTime >= rule.NextApocalypseAudioUpdate)
                    {
                        rule.NextApocalypseAudioUpdate = curTime + TimeSpan.FromSeconds(0.12);
                        var u = Math.Clamp((elapsed - fadeStart) / Math.Max(0.1f, fadeEnd - fadeStart), 0f, 1f);

                        if (IsAudioStreamActive(rule.ApocalypseAmbientStream))
                            _audio.SetVolume(rule.ApocalypseAmbientStream, MathHelper.Lerp(-4f, -45f, u));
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

            if (rule.ApocalypseStage == 3 && elapsed >= rule.ApocalypseClimaxDelay)
            {
                if (!TryGetActiveRatvar(rule, out _, out _))
                {
                    rule.ApocalypseActive = false;
                    rule.ApocalypseStage = 7;
                    rule.ApocalypseOutcome = ClockworkApocalypseOutcome.Averted;
                    rule.ActiveRatvar = null;
                    StopApocalypseAmbient(rule);

                    DispatchCentCommAnnouncement(Loc.GetString("clockwork-apocalypse-threat-cleared-announcement"), Color.Gold, playDefaultJingle: true);
                    RaiseNetworkEvent(BuildCurrentShaderPhaseEvent());

                    if (!_roundEnd.IsRoundEndRequested())
                        _roundEnd.RequestRoundEnd(TimeSpan.FromMinutes(3), checkCooldown: false, cantRecall: true);

                    continue;
                }

                rule.ApocalypseStage = 4;
                rule.ApocalypseClimaxStartTime = curTime;
                RaiseNetworkEvent(new ClockworkApocalypseOverlayEvent(
                    ClockworkWorldShaderPhase.Climax,
                    0f,
                    rule.ApocalypseClimaxDuration,
                    rule.ApocalypseClimaxFlashOffset));
            }

            if (rule.ApocalypseStage >= 4 && rule.ApocalypseStage < 7)
            {
                var climaxElapsed = (float)(curTime - rule.ApocalypseClimaxStartTime).TotalSeconds;

                if (rule.ApocalypseStage == 4 && climaxElapsed >= rule.ApocalypseClimaxWaveOffset)
                {
                    rule.ApocalypseStage = 5;

                    if (rule.ApocalypseChargeStream != null)
                        rule.ApocalypseChargeStream = _audio.Stop(rule.ApocalypseChargeStream);

                    _audio.PlayGlobal(ApocalypseWaveBlastSound, Filter.Broadcast(), false);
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
                        var waveDuration = Math.Clamp(rule.ApocalypseClimaxDuration - rule.ApocalypseClimaxWaveOffset - 1.5f, 0.25f, 19.0f);
                        rule.ApocalypseConversionStarted = true;
                        _worldConversion.StartStationConversionWave(
                            waveMapId,
                            waveEpicenter,
                            "ClockworkWorldConversion",
                            waveDuration,
                            applyEntityEffects: true);
                    }
                }

                if (rule.ApocalypseStage >= 5 && rule.ApocalypseClimaxDuration >= 4f && climaxElapsed >= rule.ApocalypseAmbientReturnOffset)
                {
                    if (!rule.ApocalypseAmbientReturned)
                    {
                        rule.ApocalypseAmbientReturned = true;
                        if (!IsAudioStreamActive(rule.ApocalypseAmbientStream))
                            rule.ApocalypseAmbientStream = StartApocalypseAmbientStream(rule, RatvarApocalypseReturnLoopSound);
                    }

                    if (IsAudioStreamActive(rule.ApocalypseAmbientStream) && curTime >= rule.NextApocalypseAudioUpdate)
                    {
                        rule.NextApocalypseAudioUpdate = curTime + TimeSpan.FromSeconds(0.15);
                        var returnT = Math.Clamp((climaxElapsed - rule.ApocalypseAmbientReturnOffset) / 4.0f, 0f, 1f);
                        _audio.SetVolume(rule.ApocalypseAmbientStream, MathHelper.Lerp(-26f, -4f, returnT));
                    }
                }

                if (rule.ApocalypseStage == 5 && climaxElapsed >= rule.ApocalypseClimaxFlashOffset)
                {
                    rule.ApocalypseStage = 6;
                    _audio.PlayGlobal(ApocalypsePowerOffSound, Filter.Broadcast(), false);
                    RaiseNetworkEvent(new ClockworkShaderImpulseEvent(1.0f, 0.45f));
                    RaiseNetworkEvent(new ClockworkCameraShakeEvent(0.55f, 1.6f));
                }

                if (climaxElapsed >= rule.ApocalypseClimaxDuration &&
                    (!rule.ApocalypseConversionStarted || !_worldConversion.HasPendingConversions))
                {
                    rule.ApocalypseStage = 7;
                    rule.ApocalypseOutcome = ClockworkApocalypseOutcome.Completed;
                    rule.ApocalypseActive = false;

                    // Сохраняем глобальный эмбиент и пост-апокалиптический шейдер на весь PostRound до рестарта.
                    if (!IsAudioStreamActive(rule.ApocalypseAmbientStream))
                        rule.ApocalypseAmbientStream = StartApocalypseAmbientStream(rule, RatvarApocalypseLoopSound);
                    else
                        _audio.SetVolume(rule.ApocalypseAmbientStream, -4f);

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

    private void UpdateRatvarJusticiars(TimeSpan curTime, float frameTime)
    {
        var query = EntityQueryEnumerator<RatvarJusticiarComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var comp, out var xform))
        {
            if (Paused(uid) || IsRitualUnavailable(uid))
                continue;

            if (curTime >= comp.NextDirectionChange || comp.CurrentDirection.LengthSquared() < 0.01f)
            {
                comp.NextDirectionChange = curTime + TimeSpan.FromSeconds(comp.DirectionChangeInterval.TotalSeconds * _random.NextFloat(0.85f, 1.3f));
                comp.DesiredDirection = ChooseRatvarDirection(uid, xform, comp.CurrentDirection);
            }

            var blend = Math.Clamp(frameTime * 0.9f, 0f, 1f);
            var smoothedDir = Vector2.Lerp(comp.CurrentDirection, comp.DesiredDirection, blend);
            if (smoothedDir.LengthSquared() < 0.0001f)
                smoothedDir = comp.DesiredDirection;
            else
                smoothedDir = Vector2.Normalize(smoothedDir);

            comp.CurrentDirection = smoothedDir;
            if (_physicsQuery.TryGetComponent(uid, out var physics))
                _physics.SetLinearVelocity(uid, smoothedDir * comp.MoveSpeed, body: physics);

            if (curTime >= comp.NextMesmerize)
            {
                comp.NextMesmerize = curTime + comp.MesmerizeInterval;
                UpdateRatvarMesmerize(uid, comp, xform);
            }

            if (curTime >= comp.NextConsume)
            {
                comp.NextConsume = curTime + comp.ConsumeInterval;
                UpdateRatvarConsume(uid, comp, xform);
            }

            if (curTime < comp.NextConversion)
                continue;

            comp.NextConversion = curTime + comp.ConversionInterval;
            _worldConversion.ConvertArea(xform.Coordinates, comp.ConversionRadius, comp.ConversionMap);

            var cultists = EntityQueryEnumerator<ClockworkCultistComponent, TransformComponent>();
            while (cultists.MoveNext(out var cultistUid, out _, out var cultistXform))
            {
                if (_mobStateQuery.TryGetComponent(cultistUid, out var mobState) && !_mobState.IsAlive(cultistUid, mobState))
                    continue;

                if (_transform.InRange(cultistXform.Coordinates, xform.Coordinates, comp.ConversionRadius))
                    _damageable.TryChangeDamage(cultistUid, BasicPulseHealDamage, true);
            }

            var animals = EntityQueryEnumerator<ClockworkAnimalComponent, TransformComponent>();
            while (animals.MoveNext(out var animalUid, out _, out var animalXform))
            {
                if (_mobStateQuery.TryGetComponent(animalUid, out var mobState) && _mobState.IsDead(animalUid, mobState))
                    continue;

                if (_transform.InRange(animalXform.Coordinates, xform.Coordinates, comp.ConversionRadius))
                    _damageable.TryChangeDamage(animalUid, BasicPulseHealDamage, true);
            }
        }
    }

    /// <summary>
    /// Оглушает живых не-культистов в прямой видимости в радиусе действия взгляда Ратвара.
    /// </summary>
    private void UpdateRatvarMesmerize(EntityUid ratvarUid, RatvarJusticiarComponent comp, TransformComponent xform)
    {
        _lookupBuffer.Clear();
        _lookup.GetEntitiesInRange(xform.Coordinates, comp.MesmerizeRange, _lookupBuffer);

        foreach (var target in _lookupBuffer)
        {
            if (target == ratvarUid ||
                TerminatingOrDeleted(target) ||
                EntityManager.IsQueuedForDeletion(target) ||
                _ghostQuery.HasComponent(target) ||
                _cultistQuery.HasComponent(target) ||
                !_humanoidQuery.HasComponent(target))
            {
                continue;
            }

            if (!_mobStateQuery.TryGetComponent(target, out var mobState) || !_mobState.IsAlive(target, mobState))
                continue;

            if (!_examine.InRangeUnOccluded(ratvarUid, target, comp.MesmerizeRange))
                continue;

            _stun.TryAddStunDuration(target, comp.MesmerizeStunDuration);
            _popup.PopupEntity(Loc.GetString("clockwork-ratvar-mesmerize-popup"), target, target, PopupType.LargeCaution);

            if (_actorQuery.TryGetComponent(target, out var actor))
            {
                var msg = Loc.GetString("clockwork-ratvar-mesmerize-popup");
                _chatMan.ChatMessageToOne(
                    ChatChannel.Server,
                    msg,
                    Loc.GetString("chat-manager-server-wrap-message", ("message", msg)),
                    target,
                    false,
                    actor.PlayerSession.Channel,
                    colorOverride: Color.Gold);
            }
        }
    }

    /// <summary>
    /// В ближней ауре перековывает не-культистов в заводных существ (игнорируя MindShield),
    /// а киборгов и ИИ переводит на законы Ратвара.
    /// </summary>
    private void UpdateRatvarConsume(EntityUid ratvarUid, RatvarJusticiarComponent comp, TransformComponent xform)
    {
        _lookupBuffer.Clear();
        _lookup.GetEntitiesInRange(xform.Coordinates, comp.ConsumeRange, _lookupBuffer);

        _consumeBuffer.Clear();
        _consumeBuffer.AddRange(_lookupBuffer);

        foreach (var target in _consumeBuffer)
        {
            if (target == ratvarUid ||
                TerminatingOrDeleted(target) ||
                EntityManager.IsQueuedForDeletion(target) ||
                _ratvarQuery.HasComponent(target) ||
                _ghostQuery.HasComponent(target) ||
                _godmodeQuery.HasComponent(target) ||
                _cultistQuery.HasComponent(target) ||
                _marauderQuery.HasComponent(target) ||
                _scarabQuery.HasComponent(target) ||
                _clockBorgQuery.HasComponent(target) ||
                _convertedAiCoreQuery.HasComponent(target))
            {
                continue;
            }

            if (!_xformQuery.TryGetComponent(target, out var targetXform))
                continue;

            if (_clockworkAnimalQuery.HasComponent(target))
            {
                if (_mobStateQuery.TryGetComponent(target, out var animalState) && !_mobState.IsDead(target, animalState))
                    _damageable.TryChangeDamage(target, RatvarAnimalFullHealDamage, true);

                continue;
            }

            var targetCoords = targetXform.Coordinates;

            if (_aiCoreQuery.TryGetComponent(target, out var aiCore))
            {
                if (_borgUpgrade.TryConvertStationAiToClockwork((target, aiCore)))
                {
                    Spawn(comp.ReforgeEffectPrototype, targetCoords);
                    _audio.PlayPvs(comp.ReforgeSound, targetCoords);
                }

                continue;
            }

            if (_borgQuery.TryGetComponent(target, out var borg))
            {
                if (_borgUpgrade.TryConvertBorgFull((target, borg)))
                {
                    Spawn(comp.ReforgeEffectPrototype, targetCoords);
                    _audio.PlayPvs(comp.ReforgeSound, targetCoords);
                    _popup.PopupEntity(Loc.GetString("clockwork-borg-converted"), target, PopupType.Large);
                }

                continue;
            }

            if (!_humanoidQuery.HasComponent(target))
            {
                if (_mobStateQuery.HasComponent(target) &&
                    _worldConversion.TryConvertMobEntity(target, comp.ConversionMap, out _, playEffect: true))
                {
                    _audio.PlayPvs(comp.ReforgeSound, targetCoords);
                }

                continue;
            }

            var isAliveTarget = _mobStateQuery.TryGetComponent(target, out var targetMobState) &&
                                _mobState.IsAlive(target, targetMobState);

            if (isAliveTarget &&
                _mind.TryGetMind(target, out var mindId, out var mindComp) &&
                mindId != default &&
                mindComp.VisitingEntity == null)
            {
                var choice = _random.Next(3);
                EntityUid newBody;
                switch (choice)
                {
                    case 0:
                        newBody = Spawn(comp.MarauderPrototype, targetCoords);
                        _mind.TransferTo(mindId, newBody, mind: mindComp);
                        if (!_roles.MindHasRole<ClockworkCultistRoleComponent>(mindId))
                            _roles.MindAddRole(mindId, "MindRoleClockworkCultist");
                        EnsureComp<ClockworkCultistComponent>(newBody);
                        break;
                    case 1:
                        newBody = Spawn(comp.CogscarabPrototype, targetCoords);
                        _mind.TransferTo(mindId, newBody, mind: mindComp);
                        if (!_roles.MindHasRole<ClockworkCultistRoleComponent>(mindId))
                            _roles.MindAddRole(mindId, "MindRoleClockworkCultist");
                        EnsureComp<ClockworkCultistComponent>(newBody);
                        break;
                    default:
                        newBody = Spawn(comp.CyborgPrototype, targetCoords);
                        _mind.TransferTo(mindId, newBody, mind: mindComp);
                        if (_borgQuery.TryGetComponent(newBody, out var newBorg))
                            _borgUpgrade.TryConvertBorgFull((newBody, newBorg));
                        break;
                }

                _audio.PlayPvs(comp.ReforgeSound, targetCoords);
                _popup.PopupEntity(Loc.GetString("clockwork-ratvar-reforged-popup"), newBody, newBody, PopupType.LargeCaution);
            }

            Spawn(comp.ReforgeEffectPrototype, targetCoords);
            if (_bodyQuery.HasComponent(target))
                _gibbing.Gib(target);
            else
                QueueDel(target);
        }
    }

    private Vector2 ChooseRatvarDirection(EntityUid ratvarUid, TransformComponent ratvarXform, Vector2 currentDir)
    {
        var ratvarMap = _transform.ToMapCoordinates(ratvarXform.Coordinates);
        var bestDistSq = 45f * 45f;
        Vector2? targetDir = null;

        var targets = EntityQueryEnumerator<HumanoidProfileComponent, MobStateComponent, TransformComponent>();
        while (targets.MoveNext(out var targetUid, out _, out var mobState, out var targetXform))
        {
            if (targetUid == ratvarUid || _cultistQuery.HasComponent(targetUid) || !_mobState.IsAlive(targetUid, mobState))
                continue;

            if (targetXform.MapID != ratvarMap.MapId)
                continue;

            var delta = _transform.ToMapCoordinates(targetXform.Coordinates).Position - ratvarMap.Position;
            var distSq = delta.LengthSquared();
            if (distSq > 0.25f && distSq < bestDistSq)
            {
                bestDistSq = distSq;
                targetDir = Vector2.Normalize(delta);
            }
        }

        if (targetDir != null)
            return targetDir.Value;

        if (ratvarXform.GridUid == null)
        {
            var nearestGridDistSq = float.MaxValue;
            Vector2? gridDir = null;
            var grids = EntityQueryEnumerator<MapGridComponent, TransformComponent>();
            while (grids.MoveNext(out _, out _, out var gridXform))
            {
                if (gridXform.MapID != ratvarMap.MapId)
                    continue;

                var delta = _transform.ToMapCoordinates(gridXform.Coordinates).Position - ratvarMap.Position;
                var distSq = delta.LengthSquared();
                if (distSq > 0.25f && distSq < nearestGridDistSq)
                {
                    nearestGridDistSq = distSq;
                    gridDir = Vector2.Normalize(delta);
                }
            }

            if (gridDir != null)
                return gridDir.Value;
        }

        if (currentDir.LengthSquared() < 0.01f)
            return _random.NextAngle().ToVec();

        var baseAngle = MathF.Atan2(currentDir.Y, currentDir.X);
        var turn = _random.NextFloat(-1.13f, 1.13f);
        var nextAngle = baseAngle + turn;
        return new Vector2(MathF.Cos(nextAngle), MathF.Sin(nextAngle));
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

    private void OnPlayerAttachedForShader(PlayerAttachedEvent args)
    {
        var ev = BuildCurrentShaderPhaseEvent();
        RaiseNetworkEvent(ev, args.Player);
    }

    private ClockworkApocalypseOverlayEvent BuildCurrentShaderPhaseEvent()
    {
        var curTime = _timing.CurTime;
        var rule = _ruleSystem.GetRule();
        if (rule != null && rule.Stage == ClockworkCultStage.HasRisen && rule.ApocalypseOutcome != ClockworkApocalypseOutcome.None)
        {
            return rule.ApocalypseOutcome == ClockworkApocalypseOutcome.Completed
                ? new ClockworkApocalypseOverlayEvent(ClockworkWorldShaderPhase.Presence, 0f, 3600f, rule.ApocalypseClimaxFlashOffset)
                : new ClockworkApocalypseOverlayEvent(ClockworkWorldShaderPhase.None);
        }

        if (rule != null && rule.ApocalypseActive)
        {
            if (rule.ApocalypseStage >= 4 && rule.ApocalypseStage < 7)
            {
                var climaxElapsed = Math.Max(0f, (float)(curTime - rule.ApocalypseClimaxStartTime).TotalSeconds);
                return new ClockworkApocalypseOverlayEvent(
                    ClockworkWorldShaderPhase.Climax,
                    climaxElapsed,
                    rule.ApocalypseClimaxDuration,
                    rule.ApocalypseClimaxFlashOffset);
            }

            if (rule.ApocalypseStage >= 1 && rule.ApocalypseStage <= 3)
            {
                var elapsed = Math.Max(0f, (float)(curTime - rule.ApocalypseStartTime).TotalSeconds);
                return new ClockworkApocalypseOverlayEvent(
                    ClockworkWorldShaderPhase.Presence,
                    elapsed,
                    rule.ApocalypseClimaxDelay,
                    rule.ApocalypseClimaxFlashOffset);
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

            if (ark.ActivationStage >= 3)
            {
                var totalStage3 = Math.Max(1f, (float)ark.CountdownDuration.TotalSeconds * (1f - ark.Stage3ProgressThreshold));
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

    private void OnArkShutdown(Entity<ArkOfClockworkJusticarComponent> ent, ref ComponentShutdown args)
    {
        StopArkSounds(ent.Comp);

        RollbackLostRitual(ent.Owner);
    }
}
