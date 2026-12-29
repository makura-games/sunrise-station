using System.Linq;
using Content.Server._Sunrise.Storyteller.Components;
using Content.Server.Jobs;
using Content.Server.Revolutionary.Components;
using Content.Shared._Sunrise.Footprints;
using Content.Shared.Anomaly.Components;
using Content.Shared.Cargo.Components;
using Content.Shared.Damage.Components;
using Content.Shared.Fluids.Components;
using Content.Shared.Ghost.Components;
using Content.Shared.Mind;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Content.Shared.Research.Components;
using Content.Shared.Roles;
using Content.Shared.Roles.Components;
using Content.Shared.Roles.Jobs;
using Content.Shared.Station.Components;
using Content.Shared.Tag;
using Content.Shared.Xenoarchaeology.Artifact.Components;
using Robust.Shared.Enums;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.Server._Sunrise.StationMetrics;

public sealed partial class StationMetricsSystem
{
    /*
     * Сбор показателей экипажа, экономики и беспорядка.
     */

    private const string SecurityDepartmentId = "Security";
    private const string SiliconDepartmentId = "Silicon";
    private const string SpecialOperationsDepartmentId = "SpecialOperations";
    private const string ErtJobPrefix = "ERT";
    private const string DeathSquadJobId = "DeathSquad";
    private const string CburnJobId = "CBURN";
    private const float DefaultAntagStress = 4f;
    private const float EmaggedSiliconStress = 2f;

    private static readonly ProtoId<TagPrototype> StorytellerIgnoreMessTag = "StorytellerIgnoreMess";
    private static readonly ProtoId<TagPrototype> TrashTag = "Trash";

    private StationMetricsSnapshot CollectRawMetrics(out float armedStationCrewScore)
    {
        var metrics = new StationMetricsSnapshot();

        CountSessions(ref metrics);
        CountCrewRoster(ref metrics);
        CountAntagsAndSpecialForces(ref metrics);
        CalculateCrewDamage(ref metrics);
        metrics.CrewDistribution = GetCrewDistribution();
        GetPlayerFlowRates(out metrics.PlayerJoinRate, out metrics.PlayerLeaveRate);
        metrics.AvailableGhostRoles = _ghostRoleSystem.GetGhostRoleCount();

        CollectEconomy(ref metrics);
        metrics.ResearchStorytellerScore = CalculateResearchStorytellerScore(out metrics.UnlockedTechnologyCount);
        EnsureResearchStorytellerBoundsCache();
        metrics.TotalTechnologyCount = _totalTechnologyCount;
        metrics.MaxResearchStorytellerScore = _maxResearchStorytellerScore;
        metrics.MaterialStrengthScore = CalculateMaterialStrengthScore();

        CalculateGridAtmosMetrics(out metrics.AtmosphereUnsafeRatio, out metrics.TotalStationTiles);
        CalculatePowerGridMetrics(out metrics.PowerGridDeficitRatio);
        GetSingularityTeslaStatus(
            out metrics.SingularityActive,
            out metrics.SingularityContained,
            out metrics.TeslaActive,
            out metrics.TeslaContained);

        metrics.AnomaliesCount = CountAnomalies();
        metrics.ActiveArtifactsCount = CountActiveArtifactNodes();
        metrics.PuddlesCount = CountPuddles();
        metrics.FootprintsCount = CountFootprints();
        metrics.TrashCount = CountTrash();
        metrics.StressAlertLevel = CalculateAlertLevelStress();

        CollectArmedCrew(ref metrics, out armedStationCrewScore);
        CollectSilicons(ref metrics);
        CollectMechs(ref metrics);
        return metrics;
    }

    private void CountSessions(ref StationMetricsSnapshot metrics)
    {
        foreach (var session in _playerManager.Sessions)
        {
            if (session.Status != SessionStatus.InGame)
                continue;

            metrics.TotalPlayers++;

            if (session.AttachedEntity is not { Valid: true } entity || Deleted(entity))
                continue;

            if (TryComp<GhostComponent>(entity, out var ghost))
            {
                if (_adminManager.IsAdmin(session))
                    continue;

                if (!_mindSystem.TryGetMind(session, out _, out var mind))
                    continue;

                if (ghost.CanReturnToBody &&
                    mind.OwnedEntity is { } owned &&
                    TryComp<MobStateComponent>(owned, out var ownedMob) &&
                    IsLiving(ownedMob) &&
                    !IsOnOtherStation(owned))
                {
                    metrics.GhostCount++;
                }

                EntityUid? body = null;
                if (mind.VisitingEntity != null)
                    body = mind.OwnedEntity;
                else if (mind.OriginalOwnedEntity != null)
                    body = GetEntity(mind.OriginalOwnedEntity.Value);

                if (body is { } bodyUid &&
                    Exists(bodyUid) &&
                    TryComp<MobStateComponent>(bodyUid, out var bodyMob) &&
                    bodyMob.CurrentState == MobState.Dead &&
                    !IsOnOtherStation(bodyUid))
                {
                    metrics.DeadCount++;
                }

                continue;
            }

            if (IsOnOtherStation(entity))
                continue;

            var hasMobState = TryComp<MobStateComponent>(entity, out var mobState);
            if (hasMobState && mobState!.CurrentState == MobState.Dead)
            {
                metrics.DeadCount++;
                continue;
            }

            if (hasMobState && !IsLiving(mobState!))
                continue;

            JobPrototype? job = null;
            if (_mindSystem.TryGetMind(entity, out var mindId, out _))
                _jobSystem.MindTryGetJob(mindId, out job);

            var specialForces = job != null && IsInDepartment(job, SpecialOperationsDepartmentId);

            metrics.AliveCount++;
            if (!specialForces)
                metrics.Decision.AliveCount++;

            if (hasMobState && job != null && IsInDepartment(job, SecurityDepartmentId))
                metrics.SecurityCount++;

            if (IsStationCrewMob(entity))
            {
                metrics.AliveCrewCount++;
                if (!specialForces)
                    metrics.Decision.AliveCrewCount++;
            }
        }
    }

    private void CountCrewRoster(ref StationMetricsSnapshot metrics)
    {
        var mindQuery = EntityQueryEnumerator<MindComponent>();
        while (mindQuery.MoveNext(out var mindId, out var mind))
        {
            if (!_jobSystem.MindTryGetJob(mindId, out var job))
                continue;

            // Должности синтетиков (борги, ИИ) используют jobEntity, поэтому их не отбрасываем.
            if (job.JobEntity != null && !IsInDepartment(job, SiliconDepartmentId))
                continue;

            EntityUid? body = mind.OwnedEntity is { } owned && Exists(owned) ? owned : null;
            if (body != null && IsOnOtherStation(body.Value))
                continue;

            var isDead = body != null &&
                         TryComp<MobStateComponent>(body.Value, out var mobState) &&
                         mobState.CurrentState == MobState.Dead;
            var isCommand = JobGrantsCommandStaff(job);

            metrics.CrewRosterCount++;
            if (isCommand)
            {
                metrics.RosterCommandCount++;
                if (isDead)
                    metrics.DeadCommandCount++;
            }
            else
            {
                metrics.RosterCrewCount++;
                if (isDead)
                    metrics.DeadCrewCount++;
            }

            // Бойцы ОБР формально попадают в ростер, но их потери не являются кризисом станции.
            if (IsInDepartment(job, SpecialOperationsDepartmentId))
                continue;

            if (isCommand)
            {
                metrics.Decision.RosterCommandCount++;
                if (isDead)
                    metrics.Decision.DeadCommandCount++;
            }
            else
            {
                metrics.Decision.RosterCrewCount++;
                if (isDead)
                    metrics.Decision.DeadCrewCount++;
            }
        }
    }

    private void CountAntagsAndSpecialForces(ref StationMetricsSnapshot metrics)
    {
        foreach (var session in _playerManager.Sessions)
        {
            if (session.Status != SessionStatus.InGame)
                continue;

            if (session.AttachedEntity is not { Valid: true } entity || Deleted(entity))
                continue;

            if (HasComp<GhostComponent>(entity) ||
                TryComp<MobStateComponent>(entity, out var mobState) && mobState.CurrentState == MobState.Dead)
                continue;

            if (!_mindSystem.TryGetMind(entity, out var mindId, out var mind))
                continue;

            var isAntag = false;
            var isLoud = false;
            var maxStress = 0f;
            var maxLoudStress = 0f;
            foreach (var role in mind.MindRoleContainer.ContainedEntities)
            {
                if (!TryComp<MindRoleComponent>(role, out var roleComp) || !roleComp.Antag)
                    continue;

                isAntag = true;
                var stress = DefaultAntagStress;
                var roleLoud = false;
                if (roleComp.AntagPrototype != null && _proto.TryIndex(roleComp.AntagPrototype, out var antagProto))
                {
                    stress = antagProto.StorytellerStress;
                    roleLoud = antagProto.StorytellerPresence switch
                    {
                        AntagPresenceType.Loud => true,
                        AntagPresenceType.Dynamic => IsDynamicAntagLoud(entity, mindId, roleComp.AntagPrototype.Value),
                        _ => false,
                    };
                }

                maxStress = MathF.Max(maxStress, stress);
                if (roleLoud)
                {
                    isLoud = true;
                    maxLoudStress = MathF.Max(maxLoudStress, stress);
                }
            }

            if (isAntag)
            {
                metrics.ActiveAntagonistCount++;
                metrics.AntagonistStressScore += maxStress;
                if (isLoud)
                {
                    metrics.LoudAntagonistCount++;
                    metrics.LoudAntagonistStressScore += maxLoudStress;
                }
                else
                {
                    metrics.SilentAntagonistCount++;
                    metrics.SilentAntagonistStressScore += maxStress;
                }
            }
            else if (IsEmaggedSilicon(entity))
            {
                // Эмагнутый борг или ИИ без явной антаг-роли всё равно считается громкой угрозой.
                metrics.ActiveAntagonistCount++;
                metrics.LoudAntagonistCount++;
                metrics.AntagonistStressScore += EmaggedSiliconStress;
                metrics.LoudAntagonistStressScore += EmaggedSiliconStress;
            }

            if (!_jobSystem.MindTryGetJob(mindId, out var job) || !IsInDepartment(job, SpecialOperationsDepartmentId))
                continue;

            metrics.ActiveErtCount++;
            if (job.ID.StartsWith(ErtJobPrefix, StringComparison.Ordinal))
                metrics.ActiveErtHelpfulCount++;
            else if (job.ID == DeathSquadJobId)
                metrics.ActiveDeathSquadCount++;
            else if (job.ID == CburnJobId)
                metrics.ActiveCburnCount++;
        }
    }

    private bool IsDynamicAntagLoud(EntityUid entity, EntityUid mindId, ProtoId<AntagPrototype> antagProto)
    {
        var ev = new CheckAntagLoudEvent(entity, mindId, antagProto);
        RaiseLocalEvent(ref ev);
        return ev.IsLoud;
    }

    private void CalculateCrewDamage(ref StationMetricsSnapshot metrics)
    {
        var totalDamage = 0f;
        var totalCount = 0;
        var crewDamage = 0f;
        var crewCount = 0;

        foreach (var session in _playerManager.Sessions)
        {
            if (session.Status != SessionStatus.InGame)
                continue;

            if (session.AttachedEntity is not { Valid: true } uid || Deleted(uid))
                continue;

            if (!TryComp<MobStateComponent>(uid, out var mobState) || !IsLiving(mobState))
                continue;

            if (!TryComp<DamageableComponent>(uid, out var damageable))
                continue;

            var damage = _damageableSystem.GetTotalDamage((uid, damageable)).Float();
            totalDamage += damage;
            totalCount++;

            if (IsSpecialForces(uid))
                continue;

            crewDamage += damage;
            crewCount++;
        }

        metrics.AverageCrewDamage = totalCount > 0 ? totalDamage / totalCount : 0f;
        metrics.Decision.AverageCrewDamage = crewCount > 0 ? crewDamage / crewCount : 0f;
    }

    private void CollectEconomy(ref StationMetricsSnapshot metrics)
    {
        var bankQuery = EntityQueryEnumerator<StationBankAccountComponent, MainStationComponent>();
        while (bankQuery.MoveNext(out var uid, out var bank, out _))
        {
            var accounts = _cargoSystem.GetAccounts((uid, bank));
            metrics.CargoBalance += accounts.TryGetValue(bank.PrimaryAccount, out var balance)
                ? balance
                : accounts.Values.Sum();
        }

        foreach (var spent in _cargoSpent.Values)
        {
            metrics.CargoSpentTotal += spent;
        }

        var serverQuery = EntityQueryEnumerator<ResearchServerComponent, TransformComponent>();
        while (serverQuery.MoveNext(out _, out var server, out var xform))
        {
            if (IsOnMainStation(xform))
                metrics.SciencePoints += server.Points;
        }
    }

    private int CountAnomalies()
    {
        var count = 0;
        var query = EntityQueryEnumerator<AnomalyComponent, TransformComponent>();
        while (query.MoveNext(out _, out _, out var xform))
        {
            if (IsOnMainStation(xform))
                count++;
        }

        return count;
    }

    private int CountActiveArtifactNodes()
    {
        var count = 0;
        var query = EntityQueryEnumerator<XenoArtifactComponent, TransformComponent>();
        while (query.MoveNext(out _, out var artifact, out var xform))
        {
            // Артефакты в подавляющих контейнерах обезврежены.
            if (artifact.Suppressed || !IsOnMainStation(xform))
                continue;

            foreach (var netNode in artifact.CachedActiveNodes)
            {
                if (!TryComp<XenoArtifactNodeComponent>(GetEntity(netNode), out var node) || node.Degraded)
                    continue;

                // Полностью изученные узлы больше не считаются активными.
                if (node.ResearchValue > 0 && node.ConsumedResearchValue >= node.ResearchValue)
                    continue;

                count++;
            }
        }

        return count;
    }

    private int CountPuddles()
    {
        var count = 0;
        var query = EntityQueryEnumerator<PuddleComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out _, out var xform))
        {
            if (!IsOnMainStation(xform) || HasComp<FootprintComponent>(uid) || _tagSystem.HasTag(uid, StorytellerIgnoreMessTag))
                continue;

            count++;
        }

        return count;
    }

    private int CountFootprints()
    {
        var stationMaps = new HashSet<MapId>();
        var stationQuery = EntityQueryEnumerator<StationDataComponent, MainStationComponent>();
        while (stationQuery.MoveNext(out _, out var stationData, out _))
        {
            foreach (var grid in stationData.Grids)
            {
                stationMaps.Add(Transform(grid).MapID);
            }
        }

        var count = 0;
        var query = EntityQueryEnumerator<FootprintComponent, TransformComponent>();
        while (query.MoveNext(out _, out var footprint, out var xform))
        {
            if (stationMaps.Contains(xform.MapID) || IsOnMainStation(xform))
                count += footprint.Marks.Count;
        }

        return count;
    }

    private int CountTrash()
    {
        var count = 0;
        var query = EntityQueryEnumerator<TagComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var tag, out var xform))
        {
            if (!tag.Tags.Contains(TrashTag) || tag.Tags.Contains(StorytellerIgnoreMessTag))
                continue;

            if (xform.GridUid == null || xform.ParentUid != xform.GridUid || !IsOnMainStation(xform))
                continue;

            if (!_containerSystem.IsEntityInContainer(uid))
                count++;
        }

        return count;
    }

    private void GetPlayerFlowRates(out float joinRate, out float leaveRate)
    {
        var cutoff = _timing.CurTime - TimeSpan.FromMinutes(10);
        _joinTimestamps.RemoveAll(t => t < cutoff);
        _leaveTimestamps.RemoveAll(t => t < cutoff);
        joinRate = _joinTimestamps.Count;
        leaveRate = _leaveTimestamps.Count;
    }

    private Dictionary<string, int> GetCrewDistribution()
    {
        var dist = new Dictionary<string, int>();
        foreach (var dept in _proto.EnumeratePrototypes<DepartmentPrototype>())
        {
            dist[dept.ID] = 0;
        }

        foreach (var session in _playerManager.Sessions)
        {
            if (session.Status != SessionStatus.InGame)
                continue;

            if (session.AttachedEntity is not { Valid: true } entity || Deleted(entity))
                continue;

            if (TryComp<MobStateComponent>(entity, out var mobState) && mobState.CurrentState == MobState.Dead)
                continue;

            if (_mindSystem.TryGetMind(entity, out var mindId, out _) && _jobSystem.MindTryGetJob(mindId, out var job))
            {
                if (_jobSystem.TryGetAllDepartments(job.ID, out var departments))
                {
                    foreach (var dept in departments)
                    {
                        if (dist.ContainsKey(dept.ID))
                        {
                            dist[dept.ID]++;
                        }
                    }
                }
            }
        }
        return dist;
    }

    private bool JobGrantsCommandStaff(JobPrototype job)
    {
        foreach (var special in job.Special)
        {
            if (special is not AddComponentSpecial componentSpecial)
                continue;

            foreach (var component in componentSpecial.Components)
            {
                if (_componentFactory.GetComponent(component.Value) is CommandStaffComponent)
                    return true;
            }
        }

        return false;
    }

    private bool IsInDepartment(JobPrototype job, string departmentId)
    {
        if (!_jobSystem.TryGetAllDepartments(job.ID, out var departments))
            return false;

        foreach (var department in departments)
        {
            if (department.ID == departmentId)
                return true;
        }

        return false;
    }

    /// <summary>
    /// Относится ли моб к ОБР, CBURN или DeathSquad.
    /// </summary>
    private bool IsSpecialForces(EntityUid mob)
    {
        return _mindSystem.TryGetMind(mob, out var mindId, out _) &&
               _jobSystem.MindTryGetJob(mindId, out var job) &&
               IsInDepartment(job, SpecialOperationsDepartmentId);
    }

    private bool IsOnMainStation(TransformComponent xform)
    {
        return xform.GridUid is { } grid &&
               _stationSystem.GetOwningStation(grid) is { } station &&
               HasComp<MainStationComponent>(station);
    }

    /// <summary>
    /// Находится ли сущность на гриде побочной станции. Космос и гриды без станции сюда не относятся.
    /// </summary>
    private bool IsOnOtherStation(EntityUid uid)
    {
        return TryComp(uid, out TransformComponent? xform) &&
               xform.GridUid is { } grid &&
               _stationSystem.GetOwningStation(grid) is { } station &&
               !HasComp<MainStationComponent>(station);
    }

    private static bool IsLiving(MobStateComponent mobState)
    {
        return mobState.CurrentState is MobState.Alive or MobState.Critical;
    }
}
