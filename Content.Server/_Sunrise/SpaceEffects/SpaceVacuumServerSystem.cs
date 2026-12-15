using Content.Server.Atmos.Components;
using Content.Server.Atmos.EntitySystems;
using Content.Shared._Sunrise.SpaceEffects;
using Content.Shared.Ghost;
using Content.Shared.Ghost.Components;
using Content.Shared.Inventory;
using Robust.Shared.Player;

namespace Content.Server._Sunrise.SpaceEffects;

/// <summary>
/// Серверная система проверки давления и герметичности скафандра со шлемом для игроков в вакууме.
/// </summary>
public sealed partial class SpaceVacuumServerSystem : EntitySystem
{
    [Dependency] private AtmosphereSystem _atmos = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private SpaceVacuumSlowdownSystem _vacuumSlowdown = default!;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<PlayerAttachedEvent>(OnPlayerAttached);
    }

    private void OnPlayerAttached(PlayerAttachedEvent args)
    {
        if (HasComp<GhostComponent>(args.Entity) || HasComp<SpaceVacuumImmuneComponent>(args.Entity))
            return;

        EnsureComp<SpaceVacuumEffectComponent>(args.Entity);
    }

    /// <inheritdoc/>
    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var query = EntityQueryEnumerator<SpaceVacuumEffectComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var vacuum, out var xform))
        {
            if (HasComp<SpaceVacuumImmuneComponent>(uid))
            {
                _vacuumSlowdown.TrySetVacuumState(
                    uid,
                    vacuum,
                    false,
                    false,
                    vacuum.FullSuitEffectMultiplier,
                    vacuum.UnprotectedAudioMultiplier);
                continue;
            }
            vacuum.Accumulator += frameTime;
            if (vacuum.Accumulator < vacuum.UpdateInterval)
                continue;

            vacuum.Accumulator = 0f;

            var mixture = _atmos.GetContainingMixture((uid, xform), false, true);
            var pressure = mixture?.Pressure ?? 0f;
            var inVacuum = pressure < vacuum.VacuumPressureThreshold;

            var multiplier = inVacuum ? GetSpaceEffectMultiplier(uid, vacuum) : vacuum.FullSuitEffectMultiplier;
            var audioMultiplier = inVacuum ? GetSpaceAudioMultiplier(uid, vacuum) : vacuum.UnprotectedAudioMultiplier;
            var isSlowed = inVacuum && !HasFullSpaceSuitProtection(uid);

            _vacuumSlowdown.TrySetVacuumState(uid, vacuum, inVacuum, isSlowed, multiplier, audioMultiplier);
        }
    }

    /// <summary>
    /// Возвращает множитель интенсивности визуальных эффектов вакуума в зависимости от надетой экипировки.
    /// </summary>
    /// <returns>0.0 для полного скафандра, 1.4 для EVA со шлемом, 2.0 без защиты.</returns>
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
    /// Проверяет, надеты ли на сущность полноценный скафандр и герметичный шлем (исключая облегчённые EVA).
    /// </summary>
    /// <returns>True, если надеты и костюм, и шлем с полной защитой от давления.</returns>
    public bool HasFullSpaceSuitProtection(EntityUid uid)
    {
        if (!IsSlotPressureProtected(uid, "outerClothing"))
            return false;

        if (!IsSlotPressureProtected(uid, "head"))
            return false;

        return true;
    }

    /// <summary>
    /// Проверяет, надеты ли на сущность хотя бы облегчённый EVA-скафандр и шлем с защитой от давления.
    /// </summary>
    /// <returns>True, если надеты и костюм, и шлем с PressureProtectionComponent.</returns>
    public bool HasAnySpaceSuitAndHelmet(EntityUid uid)
    {
        if (!_inventory.TryGetSlotEntity(uid, "outerClothing", out var outerUid) ||
            !HasComp<PressureProtectionComponent>(outerUid))
            return false;

        if (!_inventory.TryGetSlotEntity(uid, "head", out var headUid) ||
            !HasComp<PressureProtectionComponent>(headUid))
            return false;

        return true;
    }

    /// <summary>
    /// Проверяет, надет ли в указанном слоте предмет с полной защитой от давления.
    /// </summary>
    /// <returns>True, если предмет существует, защищает от давления и не помечен как слабый EVA.</returns>
    public bool IsSlotPressureProtected(EntityUid uid, string slotName)
    {
        if (!_inventory.TryGetSlotEntity(uid, slotName, out var itemUid))
            return false;

        if (!HasComp<PressureProtectionComponent>(itemUid))
            return false;

        return !HasComp<WeakSpaceSuitComponent>(itemUid);
    }
}
