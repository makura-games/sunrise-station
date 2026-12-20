using System.Globalization;
using System.Numerics;
using Content.Server._Sunrise.ClockworkCult.GameRule;
using Content.Shared._Sunrise.ClockworkCult;
using Content.Shared._Sunrise.ClockworkCult.Components;
using Content.Shared.Hands.Components;
using Content.Shared.Maps;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;

namespace Content.Server._Sunrise.ClockworkCult.Heart;

public sealed partial class HeartOfRatvarSystem
{
    private static readonly EntProtoId TestAltarProto = "SunriseAltarCredence";
    private static readonly EntProtoId TestShardProto = "SunriseStrangeShard";
    private static readonly EntProtoId TestCultRuleProto = "ClockworkCult";

    /// <summary>
    /// Допустимое положительное время или масштаб тестового сценария без переполнений таймеров.
    /// </summary>
    public static bool IsValidTestDuration(float value) => float.IsFinite(value) && value > 0f && value <= 3600f;

    /// <summary>
    /// Подготавливает и запускает полный сценарий Ковчега Правосудия для админ-команды <c>clockwork_test_ark</c>
    /// через штатные системы правила, призыва Сердца, снятия трёх печатей и активации Ковчега.
    /// </summary>
    public bool TryRunTestArkSetup(
        EntityUid playerUid,
        float? countdownSeconds,
        float? apocalypseScale,
        out string report,
        out string error)
    {
        report = string.Empty;
        error = string.Empty;

        if (countdownSeconds is { } countdown && !IsValidTestDuration(countdown))
        {
            error = Loc.GetString("cmd-clockwork_test_ark-invalid-countdown", ("value", countdown));
            return false;
        }
        if (apocalypseScale is { } scaleValue && !IsValidTestDuration(scaleValue))
        {
            error = Loc.GetString("cmd-clockwork_test_ark-invalid-scale", ("value", scaleValue));
            return false;
        }

        if (!_xformQuery.TryGetComponent(playerUid, out var playerXform))
        {
            error = Loc.GetString("cmd-clockwork_test_ark-err-no-transform");
            return false;
        }

        var rule = _ruleSystem.GetRule();
        if (rule == null)
        {
            var ruleEnt = _gameTicker.AddGameRule(TestCultRuleProto);
            _gameTicker.StartGameRule(ruleEnt);
            rule = _ruleSystem.GetRule();
        }

        if (rule == null)
        {
            error = Loc.GetString("cmd-clockwork_test_ark-err-no-rule");
            return false;
        }

        _ruleSystem.RecalculateGoals(rule);

        // Удаляем синхронно через Del, чтобы проверки в этом же тике не видели старые сущности.
        if (rule.ActiveArk is { } oldArk && !TerminatingOrDeleted(oldArk))
            Del(oldArk);
        if (rule.ActiveHeart is { } oldHeart && !TerminatingOrDeleted(oldHeart))
            Del(oldHeart);
        if (rule.ActiveRatvar is { } oldRatvar && !TerminatingOrDeleted(oldRatvar))
            Del(oldRatvar);

        StopApocalypseAmbient(rule);
        RestoreApocalypseEnvironment(rule);
        rule.VictorySecured = false;
        rule.ApocalypseOutcome = ClockworkApocalypseOutcome.None;

        var oldParts = new List<EntityUid>();
        var partCleanup = EntityQueryEnumerator<ClockworkPartComponent>();
        while (partCleanup.MoveNext(out var partUid, out _))
        {
            oldParts.Add(partUid);
        }
        foreach (var partUid in oldParts)
        {
            Del(partUid);
        }

        rule.ActiveArk = null;
        rule.ActiveHeart = null;
        rule.ActiveRatvar = null;
        rule.ApocalypseActive = false;
        rule.ApocalypseStage = ClockworkApocalypseStage.Inactive;

        if (!_cultistQuery.HasComponent(playerUid))
            _cultistSystem.TryConvertCultist(playerUid, giveConversionItem: false, rule: rule);

        if (!_cultistQuery.HasComponent(playerUid))
        {
            error = Loc.GetString("cmd-clockwork_test_ark-err-convert-failed");
            return false;
        }

        rule.ClockworkPower = Math.Max(rule.ClockworkPower, Math.Max(1500, rule.PowerGoal + 500));
        rule.PowerGoalReached = true;
        rule.BeaconGoalReached = true;
        rule.CultistGoalReached = true;
        rule.RemainingSeals = ClockworkParts.Types.Count;
        rule.Stage = ClockworkCultStage.NeedHeart;

        var zoneName = Loc.GetString("clockwork-location-unknown");
        EntityCoordinates zoneCoords = playerXform.Coordinates;
        EntityUid gridUid = default;
        Vector2i centerTile = default;
        var foundSafeSpot = false;

        foreach (var (name, zCoords) in rule.RitualZones)
        {
            if (_transform.GetGrid(zCoords) is not { } zGrid || !_gridQuery.TryGetComponent(zGrid, out var zGridComp))
                continue;

            var preferred = _maps.CoordinatesToTile(zGrid, zGridComp, zCoords);
            if (_placement.TryFindFloorArea(zGrid, zGridComp, preferred, 9, 1, out var safeCenter, interior: true))
            {
                zoneName = name;
                zoneCoords = zCoords;
                gridUid = zGrid;
                centerTile = safeCenter;
                foundSafeSpot = true;
                break;
            }
        }

        if (!foundSafeSpot)
        {
            foreach (var (name, zCoords) in rule.RitualZones)
            {
                if (_transform.GetGrid(zCoords) is { } zGrid && _gridQuery.TryGetComponent(zGrid, out var zGridComp))
                {
                    zoneName = name;
                    zoneCoords = zCoords;
                    gridUid = zGrid;
                    centerTile = _maps.CoordinatesToTile(zGrid, zGridComp, zCoords);
                    foundSafeSpot = true;
                    break;
                }
            }
        }

        if (!foundSafeSpot)
        {
            if (playerXform.GridUid is not { } pGrid || !_gridQuery.TryGetComponent(pGrid, out var pGridComp))
            {
                error = Loc.GetString("cmd-clockwork_test_ark-err-no-zone");
                return false;
            }

            zoneCoords = _transform.WithEntityId(playerXform.Coordinates, pGrid);
            zoneName = GetLocationOrUnknown(zoneCoords);
            rule.RitualZones.Add((zoneName, zoneCoords));
            gridUid = pGrid;
            var preferred = _maps.CoordinatesToTile(pGrid, pGridComp, zoneCoords);
            centerTile = _placement.TryFindFloorArea(pGrid, pGridComp, preferred, 9, 1, out var safeCenter, interior: true)
                ? safeCenter
                : preferred;
        }

        var grid = _gridQuery.GetComponent(gridUid);
        var centerCoords = _maps.GridTileToLocal(gridUid, grid, centerTile);

        _placement.PrepareArea(gridUid, grid, centerTile, 1, DebugFloorTile);
        var playerTile = _placement.PickAdjacentTile(gridUid, grid, centerTile, 2);
        _placement.PrepareArea(gridUid, grid, playerTile, 0, DebugFloorTile);
        var playerSpot = _maps.GridTileToLocal(gridUid, grid, playerTile);
        _transform.SetCoordinates(playerUid, playerSpot);

        var altarUid = Spawn(TestAltarProto, centerCoords);
        if (_xformQuery.TryGetComponent(altarUid, out var altarXform) && !altarXform.Anchored)
            _transform.AnchorEntity((altarUid, altarXform));

        var shard1 = Spawn(TestShardProto, playerSpot);
        if (TryComp<HandsComponent>(playerUid, out var handsComp))
        {
            if (!_hands.TryPickupAnyHand(playerUid, shard1, handsComp: handsComp))
            {
                _hands.TryDrop((playerUid, handsComp));
                _hands.TryPickupAnyHand(playerUid, shard1, handsComp: handsComp);
            }
        }

        if (!TryCompleteSummonHeartWithShard(altarUid, shard1, playerUid))
        {
            if (!TerminatingOrDeleted(altarUid))
                Del(altarUid);
            if (!TerminatingOrDeleted(shard1))
                Del(shard1);

            error = Loc.GetString("cmd-clockwork_test_ark-err-summon-heart-failed");
            return false;
        }

        if (rule.ActiveHeart is not { } heartUid || !_heartQuery.TryGetComponent(heartUid, out var heartComp))
        {
            error = Loc.GetString("cmd-clockwork_test_ark-err-heart-missing");
            return false;
        }

        Entity<ClockworkPartComponent>? dialPart = null;
        Entity<ClockworkPartComponent>? upperPart = null;
        Entity<ClockworkPartComponent>? lowerPart = null;

        var partQuery = EntityQueryEnumerator<ClockworkPartComponent>();
        while (partQuery.MoveNext(out var pUid, out var pComp))
        {
            switch (pComp.PartType)
            {
                case ClockworkPartType.Dial:
                    dialPart ??= (pUid, pComp);
                    break;
                case ClockworkPartType.Upper:
                    upperPart ??= (pUid, pComp);
                    break;
                case ClockworkPartType.Lower:
                    lowerPart ??= (pUid, pComp);
                    break;
            }
        }

        if (dialPart != null)
            DoInstallPart((heartUid, heartComp), dialPart.Value, playerUid);
        if (upperPart != null)
            DoInstallPart((heartUid, heartComp), upperPart.Value, playerUid);
        if (lowerPart != null)
            DoInstallPart((heartUid, heartComp), lowerPart.Value, playerUid);

        var shard2 = Spawn(TestShardProto, playerSpot);
        if (!_hands.TryPickupAnyHand(playerUid, shard2) || !TryActivateArkWithShard((heartUid, heartComp), shard2, playerUid))
        {
            error = Loc.GetString(
                "cmd-clockwork_test_ark-err-activate-ark-failed",
                ("stage", rule.Stage.ToString()),
                ("seals", rule.RemainingSeals));
            return false;
        }

        if (rule.ActiveArk is not { } arkUid || !_arkQuery.TryGetComponent(arkUid, out var arkComp))
        {
            error = Loc.GetString("cmd-clockwork_test_ark-err-ark-missing");
            return false;
        }

        if (countdownSeconds is > 0f)
        {
            arkComp.CountdownDuration = TimeSpan.FromSeconds(countdownSeconds.Value);
            arkComp.CountdownEnd = _timing.CurTime + arkComp.CountdownDuration;
            Dirty(arkUid, arkComp);
        }

        if (apocalypseScale is > 0f)
        {
            var defaults = new ClockworkCultRuleComponent();
            var scale = apocalypseScale.Value;
            rule.ApocalypseStage1Delay = Math.Max(0.1f, defaults.ApocalypseStage1Delay * scale);
            rule.ApocalypseDeltaDelay = Math.Max(0.2f, defaults.ApocalypseDeltaDelay * scale);
            rule.ApocalypseClimaxDelay = Math.Max(0.3f, defaults.ApocalypseClimaxDelay * scale);
            rule.ApocalypseChargeLeadTime = Math.Max(0.2f, defaults.ApocalypseChargeLeadTime * scale);
            rule.ApocalypseAmbientFadeLeadTime = Math.Max(0.2f, defaults.ApocalypseAmbientFadeLeadTime * scale);
            rule.ApocalypseAmbientFadeEndLeadTime = Math.Max(0.1f, defaults.ApocalypseAmbientFadeEndLeadTime * scale);
            rule.ApocalypseSilenceDuration = rule.ApocalypseClimaxDelay >= 10f
                ? 1.0f
                : Math.Max(0.1f, defaults.ApocalypseSilenceDuration * scale);
            rule.ApocalypseAudioRestoreDelay = Math.Max(0.1f, defaults.ApocalypseAudioRestoreDelay * scale);
            rule.ApocalypseAudioRestoreDuration = Math.Max(0.2f, defaults.ApocalypseAudioRestoreDuration * scale);
            rule.ApocalypseAmbientReturnOffset = Math.Max(0.1f, defaults.ApocalypseAmbientReturnOffset * scale);
            rule.ApocalypseClimaxDuration = Math.Max(0.5f, defaults.ApocalypseClimaxDuration * scale);
            rule.ApocalypseClimaxWaveOffset = Math.Max(0f, defaults.ApocalypseClimaxWaveOffset * scale);
            rule.ApocalypseClimaxFlashOffset = Math.Max(0.1f, defaults.ApocalypseClimaxFlashOffset * scale);
        }

        _transform.SetCoordinates(playerUid, playerSpot);

        var mapCoords = _transform.ToMapCoordinates(centerCoords);
        report = Loc.GetString(
            "cmd-clockwork_test_ark-report",
            ("zone", zoneName),
            ("x", mapCoords.Position.X.ToString("F1", CultureInfo.InvariantCulture)),
            ("y", mapCoords.Position.Y.ToString("F1", CultureInfo.InvariantCulture)),
            ("map", mapCoords.MapId.ToString()),
            ("countdown", arkComp.CountdownDuration.TotalSeconds.ToString("F1", CultureInfo.InvariantCulture)),
            ("breach", arkComp.BreachDuration.TotalSeconds.ToString("F1", CultureInfo.InvariantCulture)),
            ("stage1", rule.ApocalypseStage1Delay.ToString("F1", CultureInfo.InvariantCulture)),
            ("delta", rule.ApocalypseDeltaDelay.ToString("F1", CultureInfo.InvariantCulture)),
            ("climax", rule.ApocalypseClimaxDelay.ToString("F1", CultureInfo.InvariantCulture)),
            ("climaxDuration", rule.ApocalypseClimaxDuration.ToString("F1", CultureInfo.InvariantCulture)));
        return true;
    }

    private static readonly Robust.Shared.Prototypes.ProtoId<ContentTileDefinition> DebugFloorTile = "FloorSteel";
}
