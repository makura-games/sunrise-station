using Content.Server.NPC.HTN;
using Content.Shared.CombatMode.Pacification;
using Content.Shared.Damage.Components;
using Content.Shared.Humanoid;
using Content.Shared.Mech.Components;
using Content.Shared.Mobs.Components;
using Content.Shared.Silicons.Borgs.Components;
using Content.Shared.Tag;
using Content.Shared.Tools.Components;
using Content.Shared.Weapons.Melee;
using Content.Shared.Weapons.Melee.EnergySword;
using Content.Shared.Weapons.Ranged.Components;
using Robust.Shared.Prototypes;

namespace Content.Server._Sunrise.StationMetrics;

public sealed partial class StationMetricsSystem
{
    /*
     * Оценка вооружённого экипажа и боевой техники.
     */

    private const float GunWeight = 1f;
    private const float HeavyMeleeWeight = 0.5f;
    private const float LightMeleeWeight = 0.2f;
    private const float HeavyMeleeDamage = 20f;
    private const float LightMeleeDamage = 12f;
    private const float CountedMeleeDamage = 15f;

    // Теги назначения оборудования отделяют оружие от буров и плазменных резаков, у которых тоже есть урон.
    private static readonly ProtoId<TagPrototype> CombatMechTag = "CombatMech";
    private static readonly ProtoId<TagPrototype> PaddyMechTag = "PaddyMech";

    private void CollectArmedCrew(ref StationMetricsSnapshot metrics, out float stationCrewScore)
    {
        var weights = new Dictionary<EntityUid, float>();
        var armedMobs = new HashSet<EntityUid>();

        var gunQuery = EntityQueryEnumerator<GunComponent>();
        while (gunQuery.MoveNext(out var uid, out _))
        {
            if (HasComp<PacifismAllowedGunComponent>(uid) || FindArmedCrewMob(uid) is not { } mob)
                continue;

            armedMobs.Add(mob);
            weights[mob] = GunWeight;
        }

        var meleeQuery = EntityQueryEnumerator<MeleeWeaponComponent>();
        while (meleeQuery.MoveNext(out var uid, out var melee))
        {
            var damage = melee.Damage.GetTotal().Float();
            var weight = GetMeleeWeight(uid, damage);
            var counted = damage > CountedMeleeDamage;
            if (weight <= 0f && !counted)
                continue;

            if (FindArmedCrewMob(uid) is not { } mob)
                continue;

            if (counted)
                armedMobs.Add(mob);

            if (weight > 0f)
                weights[mob] = MathF.Max(weights.GetValueOrDefault(mob), weight);
        }

        stationCrewScore = 0f;
        metrics.CrewWeaponCount = armedMobs.Count;
        foreach (var (mob, weight) in weights)
        {
            metrics.ArmedCrewScore += weight;
            if (!IsSpecialForces(mob))
                stationCrewScore += weight;
        }
    }

    private float GetMeleeWeight(EntityUid uid, float damage)
    {
        // Удар прикладом не делает владельца огнестрела бойцом ближнего боя.
        if (HasComp<GunComponent>(uid) && !HasComp<PacifismAllowedGunComponent>(uid))
            return 0f;

        if (HasComp<EnergySwordComponent>(uid) || HasComp<StaminaDamageOnHitRequiresToggleComponent>(uid))
            return HeavyMeleeWeight;

        if (damage < LightMeleeDamage || HasComp<ToolComponent>(uid))
            return 0f;

        return damage >= HeavyMeleeDamage ? HeavyMeleeWeight : LightMeleeWeight;
    }

    private void CollectMechs(ref StationMetricsSnapshot metrics)
    {
        var query = EntityQueryEnumerator<MechComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var mech, out var xform))
        {
            if (mech.Broken || mech.Integrity <= 0 || mech.Energy <= 0 || !IsOnMainStation(xform))
                continue;

            if (_vehicleSystem.TryGetOperator(uid, out var pilot))
            {
                if (_mindSystem.TryGetMind(pilot.Value.Owner, out var mindId, out _) && _roleSystem.MindIsAntagonist(mindId))
                {
                    metrics.HostileMechCount++;
                    continue;
                }

                // Техника под управлением ОБР не относится к силам станции.
                if (IsSpecialForces(pilot.Value.Owner))
                    continue;
            }

            var combatModules = 0;
            foreach (var equipment in mech.EquipmentContainer.ContainedEntities)
            {
                if (IsCombatMechEquipment(equipment))
                    combatModules++;
            }

            if (combatModules > 0)
                metrics.StationCombatMechCount++;
            else
                metrics.StationUtilityMechCount++;

            metrics.MechCombatScore += StationMetricsFormulas.MechScore(mech.MaxIntegrity.Float(), combatModules);
        }
    }

    private bool IsCombatMechEquipment(EntityUid uid)
    {
        if (!_tagSystem.HasTag(uid, CombatMechTag) && !_tagSystem.HasTag(uid, PaddyMechTag))
            return false;

        return HasComp<GunComponent>(uid) ||
               TryComp<MeleeWeaponComponent>(uid, out var melee) && melee.Damage.GetTotal() > 0;
    }

    /// <summary>
    /// Находит живого члена экипажа, который несёт указанное оружие.
    /// </summary>
    private EntityUid? FindArmedCrewMob(EntityUid weapon)
    {
        return FindCarryingMob(weapon) is { } mob &&
               TryComp<MobStateComponent>(mob, out var mobState) &&
               IsLiving(mobState) &&
               IsStationCrewMob(mob)
            ? mob
            : null;
    }

    /// <summary>
    /// Мирный экипаж станции: без NPC, гостей, антагонистов и СБ, которая учитывается отдельно.
    /// </summary>
    private bool IsStationCrewMob(EntityUid mob)
    {
        if (!HasComp<HumanoidProfileComponent>(mob) && !HasComp<BorgChassisComponent>(mob))
            return false;

        if (IsOnOtherStation(mob) || HasComp<HTNComponent>(mob))
            return false;

        if (!_mindSystem.TryGetMind(mob, out var mindId, out _) || !_jobSystem.MindTryGetJob(mindId, out var job))
            return false;

        return job.JobEntity == null &&
               !IsInDepartment(job, SecurityDepartmentId) &&
               !_roleSystem.MindIsAntagonist(mindId);
    }

    private EntityUid? FindCarryingMob(EntityUid uid)
    {
        while (TryComp<TransformComponent>(uid, out var xform) && xform.ParentUid.Valid)
        {
            uid = xform.ParentUid;
            if (HasComp<MobStateComponent>(uid))
                return uid;
        }

        return null;
    }
}
