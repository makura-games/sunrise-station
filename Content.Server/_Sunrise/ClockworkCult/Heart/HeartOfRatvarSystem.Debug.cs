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
        rule.RemainingSeals = PinpointerModes.Length;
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
            if (TryFindSafe3x3Center(zGrid, zGridComp, preferred, maxRadius: 9, out var safeCenter))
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
            centerTile = TryFindSafe3x3Center(pGrid, pGridComp, preferred, maxRadius: 9, out var safeCenter)
                ? safeCenter
                : preferred;
        }

        var grid = _gridQuery.GetComponent(gridUid);
        var centerCoords = _maps.GridTileToLocal(gridUid, grid, centerTile);

        PrepareSafe3x3Area(gridUid, grid, centerTile);

        var playerTile = PickPlayerStandTile(gridUid, grid, centerTile);
        EnsureInteriorFloorTile(gridUid, grid, playerTile);
        ClearBlockingAnchoredOnTile(gridUid, grid, playerTile);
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
            // Фолбэк для узких карт, где рядом с зоной осталась стена обшивки или закрыта видимость.
            if (TryComp<ClockworkAltarComponent>(altarUid, out var altarComp) && rule.Stage == ClockworkCultStage.NeedHeart)
            {
                DoSummonHeart((altarUid, altarComp), shard1);
            }
            else
            {
                if (!TerminatingOrDeleted(altarUid))
                    Del(altarUid);
                if (!TerminatingOrDeleted(shard1))
                    Del(shard1);

                error = Loc.GetString("cmd-clockwork_test_ark-err-summon-heart-failed");
                return false;
            }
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
        if (!TryActivateArkWithShard((heartUid, heartComp), shard2, playerUid))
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

    private bool TryFindSafe3x3Center(EntityUid gridUid, MapGridComponent grid, Vector2i preferred, int maxRadius, out Vector2i safeCenter)
    {
        for (var r = 0; r <= maxRadius; r++)
        {
            for (var ox = -r; ox <= r; ox++)
            {
                for (var oy = -r; oy <= r; oy++)
                {
                    if (Math.Max(Math.Abs(ox), Math.Abs(oy)) != r)
                        continue;

                    var candidate = preferred + new Vector2i(ox, oy);
                    if (Is3x3InteriorSafe(gridUid, grid, candidate))
                    {
                        safeCenter = candidate;
                        return true;
                    }
                }
            }
        }

        safeCenter = preferred;
        return false;
    }

    private Vector2i PickPlayerStandTile(EntityUid gridUid, MapGridComponent grid, Vector2i center)
    {
        ReadOnlySpan<Vector2i> offsets =
        [
            new Vector2i(2, 0),
            new Vector2i(-2, 0),
            new Vector2i(0, 2),
            new Vector2i(0, -2),
        ];

        foreach (var offset in offsets)
        {
            var candidate = center + offset;
            var tileRef = _maps.GetTileRef(gridUid, grid, candidate);
            if (!tileRef.Tile.IsEmpty &&
                !((ContentTileDefinition)_tileDefMan[tileRef.Tile.TypeId]).MapAtmosphere &&
                !IsExteriorWallTile(gridUid, grid, candidate))
            {
                return candidate;
            }
        }

        return center + new Vector2i(2, 0);
    }

    private bool Is3x3InteriorSafe(EntityUid gridUid, MapGridComponent grid, Vector2i center)
    {
        for (var dx = -1; dx <= 1; dx++)
        {
            for (var dy = -1; dy <= 1; dy++)
            {
                var tile = center + new Vector2i(dx, dy);
                var tileRef = _maps.GetTileRef(gridUid, grid, tile);
                if (tileRef.Tile.IsEmpty ||
                    ((ContentTileDefinition)_tileDefMan[tileRef.Tile.TypeId]).MapAtmosphere ||
                    IsExteriorWallTile(gridUid, grid, tile))
                {
                    return false;
                }
            }
        }

        return true;
    }

    private void PrepareSafe3x3Area(EntityUid gridUid, MapGridComponent grid, Vector2i center)
    {
        for (var dx = -1; dx <= 1; dx++)
        {
            for (var dy = -1; dy <= 1; dy++)
            {
                var indices = center + new Vector2i(dx, dy);
                EnsureInteriorFloorTile(gridUid, grid, indices);
                ClearBlockingAnchoredOnTile(gridUid, grid, indices);
            }
        }
    }

    private void ClearBlockingAnchoredOnTile(EntityUid gridUid, MapGridComponent grid, Vector2i indices)
    {
        if (IsExteriorWallTile(gridUid, grid, indices))
            return;

        var toDelete = new List<EntityUid>();
        var anchored = _maps.GetAnchoredEntities(gridUid, grid, indices);
        while (anchored.MoveNext(out var entNullable))
        {
            if (entNullable is not { } ent)
                continue;

            if (TerminatingOrDeleted(ent) || EntityManager.IsQueuedForDeletion(ent) || _godmodeQuery.HasComponent(ent))
                continue;

            if (_physicsQuery.TryGetComponent(ent, out var phys) && phys.Hard && phys.CanCollide)
                toDelete.Add(ent);
        }

        // Удаляем синхронно через Del, чтобы IsAltarAreaClear3x3 в этом же тике не видел препятствия.
        foreach (var ent in toDelete)
        {
            Del(ent);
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

    private static readonly Robust.Shared.Prototypes.ProtoId<ContentTileDefinition> DebugFloorTile = "FloorSteel";

    private void EnsureInteriorFloorTile(EntityUid gridUid, MapGridComponent grid, Vector2i indices)
    {
        var tileRef = _maps.GetTileRef(gridUid, grid, indices);
        if (!tileRef.Tile.IsEmpty && !((ContentTileDefinition)_tileDefMan[tileRef.Tile.TypeId]).MapAtmosphere)
            return;

        var floorDef = (ContentTileDefinition)_tileDefMan[DebugFloorTile];
        _maps.SetTile(gridUid, grid, indices, new Tile(floorDef.TileId));
    }
}
