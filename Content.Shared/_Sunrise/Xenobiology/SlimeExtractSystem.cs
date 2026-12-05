using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.Chemistry.Components.SolutionManager;
using Content.Shared.EntityEffects;
using Content.Shared.EntityEffects.Effects.Solution;
using Content.Shared.Examine;
using Content.Shared.FixedPoint;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;
using System.Linq;

namespace Content.Shared._Sunrise.Xenobiology;

/// <summary>
/// Handles the general behavior of slime extracts
/// </summary>
public sealed partial class SlimeExtractSystem : EntitySystem
{
    [Dependency] private EntityManager _entityManager = default!;
    [Dependency] private SharedEntityEffectsSystem _entityEffectsSystem = default!;
    [Dependency] private SharedSolutionContainerSystem _solutionContainerSystem = default!;
    [Dependency] private IGameTiming _gameTiming = default!;
    [Dependency] private IPrototypeManager _prototypeManager = default!;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<SlimeExtractComponent, SolutionChangedEvent>(OnSolutionChanged);
        SubscribeLocalEvent<SlimeExtractActiveReactionComponent, EntityPausedEvent>(OnPaused);
        SubscribeLocalEvent<SlimeExtractActiveReactionComponent, EntityUnpausedEvent>(OnUnpaused);
        SubscribeLocalEvent<SlimeExtractComponent, ExaminedEvent>(OnExamined);
    }
    
    public bool IsSolutionRequirementFulfilled(Dictionary<ProtoId<ReagentPrototype>, FixedPoint2> requiredSolution, Solution currentSolution)
    {
        foreach (var req in requiredSolution)
        {
            var amount = currentSolution.GetTotalPrototypeQuantity(req.Key);
            if (amount < req.Value) return false;
        }
        
        return true;
    }

    public FixedPoint2 FindMinimumScalingFactor(Dictionary<ProtoId<ReagentPrototype>, FixedPoint2>requiredSolution, Solution currentSolution)
    {
        var minimumScalingFactor = FixedPoint2.MaxValue;
        foreach (var req in requiredSolution)
        {
            var amount = currentSolution.GetTotalPrototypeQuantity(req.Key);
            minimumScalingFactor = FixedPoint2.Min(minimumScalingFactor, amount/req.Value);
        }
        return minimumScalingFactor;
    }

    private void OnSolutionChanged(Entity<SlimeExtractComponent> entity, ref SolutionChangedEvent args)
    {
        if (TerminatingOrDeleted(entity.Owner) ||
            entity.Comp.RemainingUses <= 0 ||
            args.Solution.Comp.Id != entity.Comp.ContainerName)
            return;
        _entityManager.EnsureComponent<SlimeExtractActiveReactionComponent>(entity.Owner,
            out var activeReactionComponent);
        foreach (var extractReactionProto in entity.Comp.ExtractReactions)
        {
            var reaction = _prototypeManager.Index<ExtractReactionPrototype>(extractReactionProto);
            if (IsSolutionRequirementFulfilled(reaction.Requirements, args.Solution.Comp.Solution))
            {
                if (!activeReactionComponent.ActiveReactions.ContainsKey(extractReactionProto))
                    activeReactionComponent.ActiveReactions[extractReactionProto] = _gameTiming.CurTime + reaction.Delay;
            }
            else
            {
                activeReactionComponent.ActiveReactions.Remove(extractReactionProto);
            }
        }

        if (activeReactionComponent.ActiveReactions.Count == 0)
            _entityManager.RemoveComponent(entity.Owner, activeReactionComponent);
    }

    public void RefreshReactions(EntityUid uid)
    {
        if (!TryComp<SlimeExtractComponent>(uid, out var extract) ||
            extract.RemainingUses <= 0 ||
            !_solutionContainerSystem.TryGetSolution(uid, extract.ContainerName, out _, out var solution))
            return;

        var active = EnsureComp<SlimeExtractActiveReactionComponent>(uid);
        foreach (var reactionId in extract.ExtractReactions)
        {
            var reaction = _prototypeManager.Index<ExtractReactionPrototype>(reactionId);
            if (IsSolutionRequirementFulfilled(reaction.Requirements, solution))
            {
                if (!active.ActiveReactions.ContainsKey(reactionId))
                    active.ActiveReactions[reactionId] = _gameTiming.CurTime + reaction.Delay;
            }
            else
            {
                active.ActiveReactions.Remove(reactionId);
            }
        }

        if (active.ActiveReactions.Count == 0)
            RemComp<SlimeExtractActiveReactionComponent>(uid);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var query = EntityQueryEnumerator<SlimeExtractComponent, SlimeExtractActiveReactionComponent>();
        while (query.MoveNext(out var uid, out var slimeExtractComponent, out var activeReactionComponent))
        {
            if (slimeExtractComponent.RemainingUses <= 0)
            {
                RemCompDeferred<SlimeExtractActiveReactionComponent>(uid);
                continue;
            }

            bool wasActivated = false;
            bool shouldDelete = false;
            Entity<SolutionComponent>? changedSolution = null;
            Entity<SolutionComponent>? changedOutputSolution = null;
            foreach (var reactionPair in activeReactionComponent.ActiveReactions.ToArray())
            {
                if (reactionPair.Value <= _gameTiming.CurTime)
                {
                    if (!_solutionContainerSystem.TryGetSolution(uid, slimeExtractComponent.ContainerName, out var solutionComponent, out var currentSolution)) continue;
                    var reaction = _prototypeManager.Index<ExtractReactionPrototype>(reactionPair.Key);
                    if (IsSolutionRequirementFulfilled(reaction.Requirements, currentSolution))
                    {
                        var minimumScalingFactor = FindMinimumScalingFactor(reaction.Requirements, currentSolution);
                        var outputContainerName = slimeExtractComponent.OutputContainerName ?? slimeExtractComponent.ContainerName;
                        if (!_solutionContainerSystem.TryGetSolution(uid, outputContainerName, out var outputSolutionEntity, out var outputSolution))
                            continue;

                        var outputVolume = FixedPoint2.Zero;
                        foreach (var output in reaction.Outputs)
                            outputVolume += output.Value * minimumScalingFactor;

                        var freedOutputVolume = FixedPoint2.Zero;
                        if (outputSolutionEntity.Value == solutionComponent)
                        {
                            foreach (var requirement in reaction.Requirements)
                                freedOutputVolume += requirement.Value * minimumScalingFactor;
                        }

                        if (outputVolume > outputSolution.AvailableVolume + freedOutputVolume)
                            continue;

                        if (reaction.Outputs.Count > 0 && outputContainerName != slimeExtractComponent.ContainerName)
                        {
                            currentSolution.RemoveAllSolution();
                        }
                        else
                        {
                            foreach (var requirement in reaction.Requirements)
                            {
                                var reagentToRemove = new ReagentQuantity(new ReagentId(requirement.Key, null),
                                    minimumScalingFactor * requirement.Value);
                                currentSolution.RemoveReagent(reagentToRemove, false, true);
                            }
                        }

                        foreach (var output in reaction.Outputs)
                        {
                            var reagentToAdd = new ReagentQuantity(new ReagentId(output.Key, null), output.Value * minimumScalingFactor);
                            _solutionContainerSystem.TryAddReagent(outputSolutionEntity.Value, reagentToAdd, out _);
                        }

                        changedSolution = solutionComponent;
                        if (outputSolutionEntity.Value != solutionComponent)
                            changedOutputSolution = outputSolutionEntity;

                        var outputsConsumedByAreaReaction = false;
                        foreach (var effect in reaction.Effects)
                        {
                            var factor = (minimumScalingFactor * effect.ScalingFactor) + effect.ScalingOffset;
                            var effectTarget = uid;
                            if (effect.Effect is AreaReactionEffect)
                            {
                                effectTarget = outputSolutionEntity.Value.Owner;
                                outputsConsumedByAreaReaction = true;
                            }

                            _entityEffectsSystem.TryApplyEffect(effectTarget, effect.Effect, factor.Float());
                        }

                        if (outputsConsumedByAreaReaction)
                        {
                            foreach (var output in reaction.Outputs)
                            {
                                var reagentToRemove = new ReagentQuantity(new ReagentId(output.Key, null),
                                    minimumScalingFactor * output.Value);
                                outputSolution.RemoveReagent(reagentToRemove, false, true);
                            }
                        }

                        wasActivated = true;
                        if (reaction.ShouldDelete) shouldDelete = true;
                    }
                }
            }

            if (changedSolution is { } solution)
                _solutionContainerSystem.UpdateChemicals(solution);
            if (changedOutputSolution is { } changedOutput)
                _solutionContainerSystem.UpdateChemicals(changedOutput);

            if (wasActivated)
            {
                slimeExtractComponent.RemainingUses -= 1;
                Dirty(uid, slimeExtractComponent);

                if (slimeExtractComponent.OutputContainerName is not null)
                {
                    RemComp<RefillableSolutionComponent>(uid);
                    RemComp<InjectableSolutionComponent>(uid);

                    if (TryComp<SolutionTransferComponent>(uid, out var transfer))
                    {
                        transfer.CanReceive = false;
                        Dirty(uid, transfer);
                    }
                }
            }
            if (shouldDelete && slimeExtractComponent.RemainingUses <= 0)
            {
                PredictedQueueDel(uid);
            }
        }
    }

    private void OnPaused(Entity<SlimeExtractActiveReactionComponent> entity, ref EntityPausedEvent args) => entity.Comp.CurrentlyPaused = true;

    private void OnUnpaused(Entity<SlimeExtractActiveReactionComponent> entity, ref EntityUnpausedEvent args)
    {
        entity.Comp.CurrentlyPaused = false;
        foreach (var activeReaction in entity.Comp.ActiveReactions.Keys)
        {
            entity.Comp.ActiveReactions[activeReaction] += args.PausedTime;
        }
    }
    
    private void OnExamined(Entity<SlimeExtractComponent> ent, ref ExaminedEvent args)
    {
        if (!args.IsInDetailsRange)
            return;

        var str = ent.Comp.RemainingUses <= 0
            ? Loc.GetString("slime-extract-exhausted")
            : Loc.GetString("slime-extract-not-exhausted");

        args.PushMarkup(str);
    }
}
