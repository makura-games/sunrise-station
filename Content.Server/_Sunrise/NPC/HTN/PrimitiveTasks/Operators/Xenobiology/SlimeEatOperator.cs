using Content.Server._Sunrise.Xenobiology;
using Content.Server.NPC;
using Content.Server.NPC.HTN;
using Content.Server.NPC.HTN.PrimitiveTasks;
using Content.Shared._Sunrise.Xenobiology;

namespace Content.Server._Sunrise.NPC.HTN.PrimitiveTasks.Operators.Xenobiology;

public sealed partial class SlimeEatOperator : HTNOperator
{
    [Dependency] private IEntityManager _entMan = default!;
    private const string FeedTimer = "SlimeFeedTimer";
    private SlimeBrainSystem _slimeBrainSystem = default!;

    /// <summary>
    /// Target entity to eat.
    /// </summary>
    [DataField("targetKey", required: true)]
    public string TargetKey = string.Empty;
    
    public override void Initialize(IEntitySystemManager sysManager)
    {
        base.Initialize(sysManager);
        _slimeBrainSystem = sysManager.GetEntitySystem<SlimeBrainSystem>();
    }
    
    public override void TaskShutdown(NPCBlackboard blackboard, HTNOperatorStatus status)
    {
        if (blackboard.TryGetValue<EntityUid>(TargetKey, out var target, _entMan))
            _slimeBrainSystem.Release(blackboard.GetValue<EntityUid>(NPCBlackboard.Owner), target);

        blackboard.Remove<float>(FeedTimer);
        blackboard.Remove<EntityUid>(TargetKey);
        base.TaskShutdown(blackboard, status);
    }

    public override HTNOperatorStatus Update(NPCBlackboard blackboard, float frameTime)
    {
        var owner = blackboard.GetValue<EntityUid>(NPCBlackboard.Owner);
        
        if (!_entMan.TryGetComponent<SlimeComponent>(owner, out var slime))
            return HTNOperatorStatus.Failed;

        if (!blackboard.TryGetValue<EntityUid>(TargetKey, out var target, _entMan) || _entMan.Deleted(target))
            return HTNOperatorStatus.Failed;
        
        if (!_slimeBrainSystem.CanFeed(owner, target))
            return HTNOperatorStatus.Failed;

        var first = !blackboard.TryGetValue<float>(FeedTimer, out var remaining, _entMan);
        if (first)
            remaining = 3f;

        remaining -= frameTime;
        blackboard.SetValue(FeedTimer, remaining);
        if (remaining > 0)
            return HTNOperatorStatus.Continuing;

        if (!_slimeBrainSystem.TryFeed((owner, slime), target))
            return HTNOperatorStatus.Failed;

        blackboard.SetValue(FeedTimer, 1f);
        return slime.CurrentNutrition >= slime.MaxNutrition
            ? HTNOperatorStatus.Finished
            : HTNOperatorStatus.Continuing;
    }
}
