using Content.Server.NPC.HTN;
using Content.Shared.CombatMode.Pacification;
using Content.Shared.Damage.Components;
using Content.Shared.Emag.Components;
using Content.Shared.Humanoid;
using Content.Shared.Mech.Components;
using Content.Shared.Mobs.Components;
using Content.Shared.Roles;
using Content.Shared.Silicons.Borgs.Components;
using Content.Shared.Silicons.StationAi;
using Content.Shared.Tag;
using Content.Shared.Tools.Components;
using Content.Shared.Weapons.Melee;
using Content.Shared.Weapons.Melee.EnergySword;
using Content.Shared.Weapons.Ranged.Components;
using Robust.Shared.Enums;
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

    private static readonly ProtoId<AntagPrototype> SubvertedSiliconProto = "SubvertedSilicon";
    private static readonly ProtoId<AntagPrototype> GenericSiliconAntagonistProto = "GenericSiliconAntagonist";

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
    /// Учитывает живых лояльных и враждебных синтетиков (боргов и ИИ) станции.
    /// </summary>
    private void CollectSilicons(ref StationMetricsSnapshot metrics)
    {
        foreach (var session in _playerManager.Sessions)
        {
            if (session.Status != SessionStatus.InGame)
                continue;

            if (session.AttachedEntity is not { Valid: true } entity || Deleted(entity))
                continue;

            if (TryComp<MobStateComponent>(entity, out var mobState) && !IsLiving(mobState))
                continue;

            var isBorg = TryComp<BorgChassisComponent>(entity, out var borg);
            var isAi = !isBorg && IsStationAiEntity(entity);
            if (!isBorg && !isAi)
                continue;

            var isHostile = IsEmaggedSilicon(entity) ||
                            _mindSystem.TryGetMind(entity, out var mindId, out _) && _roleSystem.MindIsAntagonist(mindId);

            if (isHostile)
            {
                metrics.HostileSiliconCount++;
                continue;
            }

            if (IsOnOtherStation(entity))
                continue;

            if (isAi)
            {
                metrics.LoyalAiCount++;
                metrics.SiliconCombatScore += StationMetricsConfig.SiliconAiScore;
            }
            else
            {
                metrics.LoyalBorgCount++;
                metrics.SiliconCombatScore += HasCombatBorgModule(borg!)
                    ? StationMetricsConfig.SiliconCombatBorgScore
                    : StationMetricsConfig.SiliconUtilityBorgScore;
            }
        }
    }

    /// <summary>
    /// Определяет громкость динамических синтетиков (сабвертированный ИИ, эмагнутые и боевые нестанционные борги).
    /// Обращённые культом синтетики управляются проверкой самого культа, чтобы не раскрываться раньше времени.
    /// </summary>
    private void OnCheckSiliconAntagLoud(ref CheckAntagLoudEvent args)
    {
        if (args.IsLoud)
            return;

        if (args.AntagPrototype != SubvertedSiliconProto && args.AntagPrototype != GenericSiliconAntagonistProto)
            return;

        if (IsStationAiEntity(args.Entity))
        {
            args.IsLoud = true;
            return;
        }

        if (!TryComp<BorgChassisComponent>(args.Entity, out var borg))
            return;

        if (HasComp<EmaggedComponent>(args.Entity) || HasCombatBorgModule(borg))
            args.IsLoud = true;
    }

    private bool HasCombatBorgModule(BorgChassisComponent borg)
    {
        if (borg.ModuleContainer == null)
            return false;

        foreach (var module in borg.ModuleContainer.ContainedEntities)
        {
            if (IsCombatBorgItem(module))
                return true;

            // До первого выбора модуля предметы ещё не созданы, а при выборе они переходят в руки борга.
            if (TryComp<ItemBorgModuleComponent>(module, out var equipment))
            {
                foreach (var hand in equipment.Hands)
                {
                    if (hand.Item is { } itemId && _proto.TryIndex(itemId, out var itemProto) &&
                        IsCombatBorgItem(itemProto))
                        return true;
                }
            }

            foreach (var container in _containerSystem.GetAllContainers(module))
            {
                foreach (var item in container.ContainedEntities)
                {
                    if (IsCombatBorgItem(item))
                        return true;
                }
            }
        }

        return false;
    }

    private bool IsCombatBorgItem(EntityPrototype proto)
    {
        if (proto.TryComp<GunComponent>(out _, _componentFactory) &&
            !proto.TryComp<PacifismAllowedGunComponent>(out _, _componentFactory))
            return true;

        return proto.TryComp<MeleeWeaponComponent>(out var melee, _componentFactory) &&
               (proto.TryComp<EnergySwordComponent>(out _, _componentFactory) ||
                proto.TryComp<StaminaDamageOnHitRequiresToggleComponent>(out _, _componentFactory) ||
                !proto.TryComp<ToolComponent>(out _, _componentFactory) && melee.Damage.GetTotal().Float() >= HeavyMeleeDamage);
    }

    private bool IsCombatBorgItem(EntityUid uid)
    {
        if (HasComp<GunComponent>(uid) && !HasComp<PacifismAllowedGunComponent>(uid))
            return true;

        return TryComp<MeleeWeaponComponent>(uid, out var melee) &&
               GetMeleeWeight(uid, melee.Damage.GetTotal().Float()) >= HeavyMeleeWeight;
    }

    private bool IsStationAiEntity(EntityUid uid)
    {
        return HasComp<StationAiHeldComponent>(uid) || HasComp<StationAiCoreComponent>(uid);
    }

    private bool IsEmaggedSilicon(EntityUid uid)
    {
        return HasComp<EmaggedComponent>(uid) && (HasComp<BorgChassisComponent>(uid) || IsStationAiEntity(uid));
    }

    /// <summary>
    /// Мирный экипаж станции: без NPC, гостей, антагонистов, СБ и синтетиков (которые учитываются отдельно).
    /// </summary>
    private bool IsStationCrewMob(EntityUid mob)
    {
        if (!HasComp<HumanoidProfileComponent>(mob))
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
        while (TryComp(uid, out TransformComponent? xform) && xform.ParentUid.Valid)
        {
            uid = xform.ParentUid;
            if (HasComp<MobStateComponent>(uid))
                return uid;
        }

        return null;
    }
}
