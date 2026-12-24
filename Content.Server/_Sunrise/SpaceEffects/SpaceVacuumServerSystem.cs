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
/// Серверная система проверки давления, наличия скафандра и звуков дыхания в вакууме.
/// </summary>
public sealed partial class SpaceVacuumServerSystem : EntitySystem
{
    [Dependency] private AtmosphereSystem _atmos = default!;
    [Dependency] private InternalsSystem _internals = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private SpaceVacuumStateSystem _vacuumState = default!;

    [Dependency] private EntityQuery<PressureProtectionComponent> _pressureProtQuery = default!;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<PlayerAttachedEvent>(OnPlayerAttached);
    }

    /// <inheritdoc/>
    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var query = EntityQueryEnumerator<SpaceVacuumEffectComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var vacuum, out var xform))
        {
            if (_mobState.IsDead(uid))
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

    private void OnPlayerAttached(PlayerAttachedEvent args)
    {
        if (HasComp<GhostComponent>(args.Entity))
            return;

        EnsureComp<SpaceVacuumEffectComponent>(args.Entity);
    }

    [SubscribeLocalEvent]
    private void OnDidEquip(Entity<SpaceVacuumEffectComponent> ent, ref DidEquipEvent args)
    {
        if (args.Slot is not ("outerClothing" or "head"))
            return;

        RefreshEquipmentVacuumState(ent.Owner, ent.Comp);
    }

    [SubscribeLocalEvent]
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
    /// Возвращает множитель интенсивности визуальных эффектов вакуума (на 0 кПа) в зависимости от наличия защиты.
    /// </summary>
    /// <returns>Множитель для скафандра со шлемом или множитель для незащищённого персонажа.</returns>
    public float GetSpaceEffectMultiplier(EntityUid uid, SpaceVacuumEffectComponent vacuum)
    {
        return HasSpaceSuitProtection(uid)
            ? vacuum.FullSuitEffectMultiplier
            : vacuum.UnprotectedEffectMultiplier;
    }

    /// <summary>
    /// Возвращает множитель звуковой окклюзии (на 0 кПа) в зависимости от наличия защиты.
    /// </summary>
    /// <returns>Множитель окклюзии в скафандре со шлемом или без защиты.</returns>
    public float GetSpaceAudioMultiplier(EntityUid uid, SpaceVacuumEffectComponent vacuum)
    {
        return HasSpaceSuitProtection(uid)
            ? vacuum.FullSuitAudioMultiplier
            : vacuum.UnprotectedAudioMultiplier;
    }

    /// <summary>
    /// Проверяет, надеты ли на сущность скафандр и герметичный шлем с защитой от низкого давления.
    /// </summary>
    /// <returns>True, если и костюм, и шлем защищают от низкого давления.</returns>
    public bool HasSpaceSuitProtection(EntityUid uid)
    {
        return IsSlotPressureProtected(uid, "outerClothing") &&
               IsSlotPressureProtected(uid, "head");
    }

    /// <summary>
    /// Проверяет, надет ли в указанном слоте предмет с защитой от низкого давления.
    /// </summary>
    /// <returns>True, если предмет надет в слот и защищает от низкого давления.</returns>
    public bool IsSlotPressureProtected(EntityUid uid, string slotName)
    {
        if (!_inventory.TryGetSlotEntity(uid, slotName, out var itemUid))
            return false;

        return HasLowPressureProtection(itemUid);
    }

    /// <summary>
    /// Проверяет, надеты ли на сущность скафандр со шлемом и работают ли интерналы (дыхание из баллона).
    /// </summary>
    /// <returns>True, если персонаж дышит из баллона в скафандре со шлемом.</returns>
    public bool HasActiveSuitInternals(EntityUid uid)
    {
        return HasSpaceSuitProtection(uid) && _internals.AreInternalsWorking(uid);
    }

    private bool HasLowPressureProtection(EntityUid? itemUid)
    {
        return _pressureProtQuery.TryComp(itemUid, out var prot) && prot.LowPressureMultiplier > 1f;
    }
}
