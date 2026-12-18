using System.Threading;
using System.Threading.Tasks;
using Content.Server._Sunrise.Xenobiology;
using Content.Server.NPC;
using Content.Server.NPC.HTN.PrimitiveTasks;
using Content.Server.NPC.Pathfinding;
using Content.Shared._Sunrise.Xenobiology;
using Content.Shared.Interaction;

namespace Content.Server._Sunrise.NPC.HTN.PrimitiveTasks.Operators.Xenobiology;

public sealed partial class SlimeTargetKnownEdibleTargetOperator : HTNOperator
{
    [Dependency] private IEntityManager _entManager = default!;
    
    private SlimeBrainSystem _slimeBrainSystem = default!;
    private EntityLookupSystem _lookup = default!;
    private PathfindingSystem _pathfinding = default!;
    
    /// <summary>
    /// Target entity to eat.
    /// </summary>
    [DataField("targetKey", required: true)]
    public string TargetKey = string.Empty;
    
    /// <summary>
    /// Target entitycoordinates to move to.
    /// </summary>
    [DataField("targetMoveKey", required: true)]
    public string TargetMoveKey = string.Empty;
    
    public override void Initialize(IEntitySystemManager sysManager)
    {
        base.Initialize(sysManager);
        _slimeBrainSystem = sysManager.GetEntitySystem<SlimeBrainSystem>();
        _lookup = sysManager.GetEntitySystem<EntityLookupSystem>();
        _pathfinding = sysManager.GetEntitySystem<PathfindingSystem>();
    }
    
    public override async Task<(bool Valid, Dictionary<string, object>? Effects)> Plan(NPCBlackboard blackboard,
        CancellationToken cancelToken)
    {
        var owner = blackboard.GetValue<EntityUid>(NPCBlackboard.Owner);
        
        if (!_entManager.TryGetComponent<SlimeComponent>(owner, out var slime))
            return (false, null);

        var knownFood = _slimeBrainSystem.AcquireTargetFoods();
        foreach (var entity in _lookup.GetEntitiesInRange(owner, _slimeBrainSystem.FoodSearchRange))
        {
            if (!knownFood.Contains(entity)) continue;

            var pathRange = SlimeSystem.EatRange;
            var path = await _pathfinding.GetPath(owner, entity, pathRange, cancelToken);

            if (path.Result == PathResult.NoPath)
                continue;

            if (!_entManager.TryGetComponent<TransformComponent>(entity, out var targetTransform) ||
                !_slimeBrainSystem.IsEdibleBySlimeTest(entity))
            {
                continue;
            }

            return (true, new Dictionary<string, object>()
            {
                {TargetKey, entity},
                {TargetMoveKey, targetTransform.Coordinates},
                {"SlimeEatRange", SlimeSystem.EatRange},
                {NPCBlackboard.PathfindKey, path},
            });
        }
        
        return (false, null);
    }
}
