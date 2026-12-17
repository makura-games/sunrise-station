using Content.Server.Atmos.Components;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Body.Systems;
using Content.Server.Temperature.Systems;
using Content.Shared._Sunrise.SpaceEffects;
using Content.Shared.Ghost.Components;
using Content.Shared.Inventory;
using Content.Shared.Inventory.Events;
using Content.Shared.Temperature.Components;
using Robust.Shared.Player;

namespace Content.Server._Sunrise.SpaceEffects;

/// <summary>
/// Серверная система проверки давления, герметичности скафандра, дыхания, стадий переохлаждения и снижения температуры тела.
/// </summary>
public sealed partial class SpaceVacuumServerSystem : EntitySystem
{
    /// <summary>
    /// Зависимости серверной системы вакуума.
    /// </summary>
    [Dependency] private AtmosphereSystem _atmos = default!;
    [Dependency] private InternalsSystem _internals = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private SpaceVacuumStateSystem _vacuumState = default!;
    [Dependency] private TemperatureSystem _temperature = default!;

    private EntityQuery<SpaceVacuumImmuneComponent> _immuneQuery;
    private EntityQuery<PressureProtectionComponent> _pressureProtQuery;
    private EntityQuery<WeakSpaceSuitComponent> _weakSuitQuery;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();

        _immuneQuery = GetEntityQuery<SpaceVacuumImmuneComponent>();
        _pressureProtQuery = GetEntityQuery<PressureProtectionComponent>();
        _weakSuitQuery = GetEntityQuery<WeakSpaceSuitComponent>();

        SubscribeLocalEvent<PlayerAttachedEvent>(OnPlayerAttached);
        SubscribeLocalEvent<SpaceVacuumEffectComponent, DidUnequipEvent>(OnDidUnequip);
    }

    private void OnPlayerAttached(PlayerAttachedEvent args)
    {
        if (HasComp<GhostComponent>(args.Entity) || _immuneQuery.HasComp(args.Entity))
            return;

        EnsureComp<SpaceVacuumEffectComponent>(args.Entity);
    }

    private void OnDidUnequip(Entity<SpaceVacuumEffectComponent> ent, ref DidUnequipEvent args)
    {
        if (args.Slot is not ("outerClothing" or "head"))
            return;

        if (ent.Comp.IsBreathingInSuit && !HasActiveSuitInternals(ent.Owner))
        {
            _vacuumState.TrySetVacuumState(
                ent.Owner,
                ent.Comp,
                ent.Comp.InVacuum,
                ent.Comp.FreezeStage,
                false,
                ent.Comp.EffectMultiplier,
                ent.Comp.AudioEffectMultiplier);
        }
    }

    /// <summary>
    /// Возвращает множитель интенсивности визуальных эффектов вакуума в зависимости от надетой экипировки.
    /// </summary>
    /// <returns>0.0 для полного скафандра и EVA, 2.0 без защиты.</returns>
    public float GetSpaceEffectMultiplier(EntityUid uid, SpaceVacuumEffectComponent vacuum)
    {
        if (HasFullSpaceSuitProtection(uid))
            return vacuum.FullSuitEffectMultiplier;

        if (HasAnySpaceSuitAndHelmet(uid))
            return vacuum.WeakSuitEffectMultiplier;

        return vacuum.UnprotectedEffectMultiplier;
    }

    /// <summary>
    /// Возвращает множитель звуковой окклюзии в зависимости от надетой экипировки.
    /// </summary>
    /// <returns>1.15 для полного скафандра, 1.08 для EVA со шлемом, 1.0 без защиты.</returns>
    public float GetSpaceAudioMultiplier(EntityUid uid, SpaceVacuumEffectComponent vacuum)
    {
        if (HasFullSpaceSuitProtection(uid))
            return vacuum.FullSuitAudioMultiplier;

        if (HasAnySpaceSuitAndHelmet(uid))
            return vacuum.WeakSuitAudioMultiplier;

        return vacuum.UnprotectedAudioMultiplier;
    }

    /// <summary>
    /// Возвращает длительность следующей стадии замерзания (в секундах) для текущей стадии и экипировки.
    /// </summary>
    /// <returns>Длительность стадии в секундах.</returns>
    public float GetCurrentStageDuration(EntityUid uid, SpaceVacuumEffectComponent vacuum, int stage)
    {
        var isEva = HasAnySpaceSuitAndHelmet(uid);
        return stage switch
        {
            0 => isEva ? vacuum.WeakSuitStageOneDuration : vacuum.StageOneDuration,
            1 => isEva ? vacuum.WeakSuitStageTwoDuration : vacuum.StageTwoDuration,
            _ => isEva ? vacuum.WeakSuitStageThreeDuration : vacuum.StageThreeDuration
        };
    }

    /// <summary>
    /// Проверяет, надеты ли на сущность полноценный скафандр и герметичный шлем (исключая облегчённые EVA).
    /// </summary>
    /// <returns>True, если надеты и костюм, и шлем с полной защитой от низкого давления.</returns>
    public bool HasFullSpaceSuitProtection(EntityUid uid)
    {
        if (!IsSlotPressureProtected(uid, "outerClothing"))
            return false;

        if (!IsSlotPressureProtected(uid, "head"))
            return false;

        return true;
    }

    /// <summary>
    /// Проверяет, надеты ли на сущность хотя бы облегчённый EVA-скафандр и шлем с защитой от низкого давления.
    /// </summary>
    /// <returns>True, если надеты и костюм, и шлем с защитой от низкого давления.</returns>
    public bool HasAnySpaceSuitAndHelmet(EntityUid uid)
    {
        if (!_inventory.TryGetSlotEntity(uid, "outerClothing", out var outerUid) ||
            !HasLowPressureProtection(outerUid))
            return false;

        if (!_inventory.TryGetSlotEntity(uid, "head", out var headUid) ||
            !HasLowPressureProtection(headUid))
            return false;

        return true;
    }

    /// <summary>
    /// Проверяет, надет ли в указанном слоте предмет с полной защитой от низкого давления.
    /// </summary>
    /// <returns>True, если предмет существует, защищает от низкого давления и не помечен как слабый EVA.</returns>
    public bool IsSlotPressureProtected(EntityUid uid, string slotName)
    {
        if (!_inventory.TryGetSlotEntity(uid, slotName, out var itemUid))
            return false;

        if (!HasLowPressureProtection(itemUid))
            return false;

        return !_weakSuitQuery.HasComp(itemUid);
    }

    /// <summary>
    /// Проверяет, надеты ли на сущность скафандр со шлемом и работают ли интерналы (дыхание из баллона).
    /// </summary>
    /// <returns>True, если персонаж дышит из баллона в скафандре со шлемом.</returns>
    public bool HasActiveSuitInternals(EntityUid uid)
    {
        if (!HasAnySpaceSuitAndHelmet(uid))
            return false;

        return _internals.AreInternalsWorking(uid);
    }

    private bool HasLowPressureProtection(EntityUid? itemUid)
    {
        return _pressureProtQuery.TryComp(itemUid, out var prot) && prot.LowPressureMultiplier > 1f;
    }

    private int CalculateNextFreezeStage(EntityUid uid, SpaceVacuumEffectComponent vacuum, bool isFreezing, float dt)
    {
        var stage = vacuum.FreezeStage;

        if (isFreezing)
        {
            if (stage >= 3)
            {
                vacuum.StageProgress = 1f;
                return 3;
            }

            var remainingDt = dt;
            while (remainingDt > 0f && stage < 3)
            {
                var duration = MathF.Max(0.1f, GetCurrentStageDuration(uid, vacuum, stage));
                var remainingStageTime = (1f - vacuum.StageProgress) * duration;

                if (remainingDt >= remainingStageTime)
                {
                    remainingDt -= remainingStageTime;
                    vacuum.StageProgress = 0f;
                    stage++;
                }
                else
                {
                    vacuum.StageProgress += remainingDt / duration;
                    remainingDt = 0f;
                }
            }

            if (stage >= 3)
                vacuum.StageProgress = 1f;

            return stage;
        }

        if (stage > 0 || vacuum.StageProgress > 0f)
        {
            var stageWarmup = MathF.Max(0.1f, vacuum.WarmupDuration / 3f);
            var remainingDt = dt;

            while (remainingDt > 0f && (stage > 0 || vacuum.StageProgress > 0f))
            {
                var remainingWarmupTime = vacuum.StageProgress * stageWarmup;

                if (remainingDt >= remainingWarmupTime)
                {
                    remainingDt -= remainingWarmupTime;
                    if (stage > 0)
                    {
                        stage--;
                        vacuum.StageProgress = 1f;
                    }
                    else
                    {
                        vacuum.StageProgress = 0f;
                        remainingDt = 0f;
                    }
                }
                else
                {
                    vacuum.StageProgress -= remainingDt / stageWarmup;
                    remainingDt = 0f;
                }
            }

            if (stage == 0 && vacuum.StageProgress < 0f)
                vacuum.StageProgress = 0f;
        }

        return stage;
    }
    private void ApplyBodyCooling(EntityUid uid, SpaceVacuumEffectComponent vacuum, int currentStage, float dt)
    {
        if (currentStage <= 0)
        {
            vacuum.CoolingAccumulator = 0f;
            return;
        }

        var (interval, tempDrop) = currentStage switch
        {
            1 => (vacuum.StageOneCoolingInterval, vacuum.StageOneTempDrop),
            2 => (vacuum.StageTwoCoolingInterval, vacuum.StageTwoTempDrop),
            _ => (vacuum.StageThreeCoolingInterval, vacuum.StageThreeTempDrop)
        };

        var safeInterval = MathF.Max(0.1f, interval);
        vacuum.CoolingAccumulator += dt;

        while (vacuum.CoolingAccumulator >= safeInterval)
        {
            vacuum.CoolingAccumulator -= safeInterval;

            if (TryComp<TemperatureComponent>(uid, out var temp) && temp.Temperature > vacuum.MinBodyTemperature)
            {
                var actualDrop = MathF.Min(tempDrop, temp.Temperature - vacuum.MinBodyTemperature);
                var capacity = temp.HeatCapacity > 0f ? temp.HeatCapacity : temp.SpecificHeat;
                var heatLoss = actualDrop * capacity;
                _temperature.ChangeHeat((uid, temp), -heatLoss, ignoreHeatResistance: true);
            }
        }
    }

    /// <inheritdoc/>
    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var query = EntityQueryEnumerator<SpaceVacuumEffectComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var vacuum, out var xform))
        {
            if (_immuneQuery.HasComp(uid))
            {
                vacuum.StageProgress = 0f;
                vacuum.CoolingAccumulator = 0f;
                _vacuumState.TrySetVacuumState(
                    uid,
                    vacuum,
                    false,
                    0,
                    false,
                    vacuum.FullSuitEffectMultiplier,
                    vacuum.UnprotectedAudioMultiplier);
                continue;
            }

            var isBreathingInSuit = HasActiveSuitInternals(uid);
            if (vacuum.IsBreathingInSuit != isBreathingInSuit)
            {
                _vacuumState.TrySetVacuumState(
                    uid,
                    vacuum,
                    vacuum.InVacuum,
                    vacuum.FreezeStage,
                    isBreathingInSuit,
                    vacuum.EffectMultiplier,
                    vacuum.AudioEffectMultiplier);
            }

            vacuum.Accumulator += frameTime;
            if (vacuum.Accumulator < vacuum.UpdateInterval)
                continue;

            var dt = vacuum.Accumulator;
            vacuum.Accumulator = 0f;

            var mixture = _atmos.GetContainingMixture((uid, xform), false, true);
            var pressure = mixture?.Pressure ?? 0f;
            var inVacuum = pressure < vacuum.VacuumPressureThreshold;
            var isFreezing = inVacuum && !HasFullSpaceSuitProtection(uid);

            var nextStage = CalculateNextFreezeStage(uid, vacuum, isFreezing, dt);

            if (isFreezing)
            {
                ApplyBodyCooling(uid, vacuum, nextStage, dt);
            }
            else
            {
                vacuum.CoolingAccumulator = 0f;
            }

            var multiplier = inVacuum ? GetSpaceEffectMultiplier(uid, vacuum) : vacuum.FullSuitEffectMultiplier;
            var audioMultiplier = inVacuum ? GetSpaceAudioMultiplier(uid, vacuum) : vacuum.UnprotectedAudioMultiplier;

            _vacuumState.TrySetVacuumState(
                uid,
                vacuum,
                inVacuum,
                nextStage,
                isBreathingInSuit,
                multiplier,
                audioMultiplier);
        }
    }
}
