using Content.Server.Atmos.Components;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Body.Systems;
using Content.Shared._Sunrise.SpaceEffects;
using Content.Shared.Ghost.Components;
using Content.Shared.Inventory;
using Content.Shared.Inventory.Events;
using Content.Shared.Mobs.Systems;
using Robust.Shared.Player;

namespace Content.Server._Sunrise.SpaceEffects;

/// <summary>
/// Серверная система проверки давления, герметичности скафандра и звуков дыхания в вакууме.
/// </summary>
public sealed partial class SpaceVacuumServerSystem : EntitySystem
{
    /// <summary>
    /// Зависимости серверной системы вакуума.
    /// </summary>
    [Dependency] private AtmosphereSystem _atmos = default!;
    [Dependency] private InternalsSystem _internals = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private SpaceVacuumStateSystem _vacuumState = default!;

    [Dependency] private EntityQuery<SpaceVacuumImmuneComponent> _immuneQuery = default!;
    [Dependency] private EntityQuery<PressureProtectionComponent> _pressureProtQuery = default!;
    [Dependency] private EntityQuery<WeakSpaceSuitComponent> _weakSuitQuery = default!;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<PlayerAttachedEvent>(OnPlayerAttached);
        SubscribeLocalEvent<SpaceVacuumEffectComponent, DidEquipEvent>(OnDidEquip);
        SubscribeLocalEvent<SpaceVacuumEffectComponent, DidUnequipEvent>(OnDidUnequip);
    }

    private void OnPlayerAttached(PlayerAttachedEvent args)
    {
        if (HasComp<GhostComponent>(args.Entity) || _immuneQuery.HasComp(args.Entity))
            return;

        EnsureComp<SpaceVacuumEffectComponent>(args.Entity);
    }

    private void OnDidEquip(Entity<SpaceVacuumEffectComponent> ent, ref DidEquipEvent args)
    {
        if (args.Slot is not ("outerClothing" or "head"))
            return;

        RefreshEquipmentVacuumState(ent.Owner, ent.Comp);
    }

    private void OnDidUnequip(Entity<SpaceVacuumEffectComponent> ent, ref DidUnequipEvent args)
    {
        if (args.Slot is not ("outerClothing" or "head"))
            return;

        RefreshEquipmentVacuumState(ent.Owner, ent.Comp);
    }

    private void RefreshEquipmentVacuumState(EntityUid uid, SpaceVacuumEffectComponent comp)
    {
        var isBreathing = HasActiveSuitInternals(uid);
        var intensity = comp.InVacuum ? comp.VacuumIntensity : 0f;
        var multiplier = GetSpaceEffectMultiplier(uid, comp) * intensity;
        var audioMultiplier = GetSpaceAudioMultiplier(uid, comp) * intensity;

        _vacuumState.TrySetVacuumState(
            uid,
            comp,
            comp.InVacuum,
            intensity,
            isBreathing,
            multiplier,
            audioMultiplier);
    }

    /// <summary>
    /// Возвращает максимальный множитель интенсивности визуальных эффектов вакуума (на 0 кПа) в зависимости от экипировки.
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
    /// Возвращает максимальный множитель звуковой окклюзии (на 0 кПа) в зависимости от экипировки.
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

    /// <inheritdoc/>
    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var query = EntityQueryEnumerator<SpaceVacuumEffectComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var vacuum, out var xform))
        {
            if (_immuneQuery.HasComp(uid) || _mobState.IsDead(uid))
            {
                _vacuumState.TrySetVacuumState(
                    uid,
                    vacuum,
                    false,
                    0f,
                    false,
                    0f,
                    0f);
                continue;
            }

            var isBreathingInSuit = HasActiveSuitInternals(uid);
            if (vacuum.IsBreathingInSuit != isBreathingInSuit)
            {
                _vacuumState.TrySetVacuumState(
                    uid,
                    vacuum,
                    vacuum.InVacuum,
                    vacuum.VacuumIntensity,
                    isBreathingInSuit,
                    vacuum.EffectMultiplier,
                    vacuum.AudioEffectMultiplier);
            }

            vacuum.Accumulator += frameTime;
            if (vacuum.Accumulator < vacuum.UpdateInterval)
                continue;

            vacuum.Accumulator = 0f;

            var mixture = _atmos.GetContainingMixture((uid, xform), false, true);
            var pressure = mixture?.Pressure ?? 0f;
            var startPressure = MathF.Max(0.01f, vacuum.EffectStartPressure);
            var intensity = Math.Clamp((startPressure - pressure) / startPressure, 0f, 1f);
            var inVacuum = intensity > 0f;

            var multiplier = GetSpaceEffectMultiplier(uid, vacuum) * intensity;
            var audioMultiplier = GetSpaceAudioMultiplier(uid, vacuum) * intensity;

            _vacuumState.TrySetVacuumState(
                uid,
                vacuum,
                inVacuum,
                intensity,
                isBreathingInSuit,
                multiplier,
                audioMultiplier);
        }
    }
}
