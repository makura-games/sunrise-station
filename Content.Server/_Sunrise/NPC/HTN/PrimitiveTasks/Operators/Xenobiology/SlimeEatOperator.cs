using Content.Server._Sunrise.Xenobiology;
using Content.Server.NPC;
using Content.Server.NPC.HTN;
using Content.Server.NPC.HTN.PrimitiveTasks;
using Content.Shared._Sunrise.Xenobiology;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;

namespace Content.Server._Sunrise.NPC.HTN.PrimitiveTasks.Operators.Xenobiology;

public sealed partial class SlimeEatOperator : HTNOperator
{
    [Dependency] private IEntityManager _entMan = default!;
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
        var owner = blackboard.GetValue<EntityUid>(NPCBlackboard.Owner);
        if (_entMan.TryGetComponent<SlimeFeedingComponent>(owner, out var feeding))
            _slimeBrainSystem.Release(owner, feeding.Target);
        else if (blackboard.TryGetValue<EntityUid>(TargetKey, out var target, _entMan))
            _slimeBrainSystem.Release(owner, target);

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
        
        if (!_slimeBrainSystem.ContinueFeeding((owner, slime), target))
        {
            if (slime.CurrentNutrition >= slime.MaxNutrition &&
                _entMan.TryGetComponent<MobStateComponent>(target, out var targetState) &&
                targetState.CurrentState == MobState.Dead)
                return HTNOperatorStatus.Finished;

            return HTNOperatorStatus.Failed;
        }

        return slime.CurrentNutrition >= slime.MaxNutrition &&
               (!_entMan.TryGetComponent<MobStateComponent>(target, out var state) || state.CurrentState != MobState.Critical)
            ? HTNOperatorStatus.Finished
            : HTNOperatorStatus.Continuing;
    }
}
