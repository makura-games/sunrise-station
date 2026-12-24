using System.Threading;
using System.Threading.Tasks;
using Content.Server.NPC;
using Content.Server.NPC.HTN;
using Content.Server.NPC.HTN.PrimitiveTasks;
using Content.Shared._Sunrise.Xenobiology;
using Robust.Shared.Timing;

namespace Content.Server._Sunrise.NPC.HTN.PrimitiveTasks.Operators.Xenobiology;

public sealed partial class SlimeSplitOperator : HTNOperator
{
    [Dependency] private IEntityManager _entMan = default!;
    [Dependency] private IGameTiming _timing = default!;
    private SlimeSystem _slimeSystem = default!;
    
    /// <summary>
    /// The amount of slimes to split into
    /// </summary>
    [DataField("splitAmount", required: true)]
    public int SplitAmount = 0!;
    
    public override void Initialize(IEntitySystemManager sysManager)
    {
        base.Initialize(sysManager);
        _slimeSystem = sysManager.GetEntitySystem<SlimeSystem>();
    }

    public override Task<(bool Valid, Dictionary<string, object>? Effects)> Plan(NPCBlackboard blackboard,
        CancellationToken cancelToken)
    {
        var owner = blackboard.GetValue<EntityUid>(NPCBlackboard.Owner);

        if (!_entMan.TryGetComponent<SlimeComponent>(owner, out var slime) ||
            !slime.CanSplit ||
            !IsReadyForDivision(slime, _timing.CurTime))
            return Task.FromResult<(bool Valid, Dictionary<string, object>? Effects)>((false, null));

        return Task.FromResult<(bool Valid, Dictionary<string, object>? Effects)>((true, null));
    }
    
    public override HTNOperatorStatus Update(NPCBlackboard blackboard, float frameTime)
    {
        var owner = blackboard.GetValue<EntityUid>(NPCBlackboard.Owner);
        
        if (!_entMan.TryGetComponent<SlimeComponent>(owner, out var slime))
            return HTNOperatorStatus.Failed;

        if (!slime.CanSplit || !IsReadyForDivision(slime, _timing.CurTime))
            return HTNOperatorStatus.Failed;

        if (!_slimeSystem.QueueSlimeSplit((owner, slime), SplitAmount))
            return HTNOperatorStatus.Failed;

        return HTNOperatorStatus.Finished;
    }

    public static bool IsReadyToSplit(SlimeComponent slime) => slime.CurrentNutrition >= slime.MaxNutrition;

    private static bool IsReadyForDivision(SlimeComponent slime, TimeSpan currentTime) =>
        IsReadyToSplit(slime) &&
        slime.SplitReadyAt is { } splitReadyAt &&
        currentTime >= splitReadyAt;
}
