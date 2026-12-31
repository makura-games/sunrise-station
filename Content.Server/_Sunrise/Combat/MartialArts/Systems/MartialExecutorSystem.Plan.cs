using System.Numerics;
using Content.Shared._Sunrise.Combat;
using Content.Shared._Sunrise.Combat.MartialArts.Components;
using Content.Shared._Sunrise.Combat.MartialArts.Conditions;
using Content.Shared._Sunrise.Combat.MartialArts.Effects;
using Content.Shared._Sunrise.Combat.MartialArts.Events;
using Content.Shared._Sunrise.Combat.MartialArts.Modifiers;
using Content.Shared._Sunrise.Combat.MartialArts.Prototypes;
using Content.Shared.Bed.Sleep;
using Content.Shared.Damage;
using Content.Shared.Damage.Components;
using Content.Shared.FixedPoint;
using Content.Shared.Inventory.VirtualItem;
using Content.Shared.Movement.Components;
using Content.Shared.Pulling.Events;
using Content.Shared.Stunnable;
using Robust.Shared.Prototypes;

namespace Content.Server._Sunrise.Combat.MartialArts.Systems;

public sealed partial class MartialExecutorSystem
{
    // Планирование не меняет сущности. Копии проекции позволяют целиком пропустить необязательный набор.
    private bool PrepareEffects(MartialEffect[] effects, in MartialActionContext input,
        ProtoId<MartialArtPrototype> style, ExecutionPlan plan, int depth)
    {
        if (depth > MartialMovePrototype.MaxDepth)
        {
            plan.Budget.Exceeded = true;
            return false;
        }

        foreach (var effect in effects)
        {
            if (plan.Budget.Exceeded || ++plan.Budget.Visited > MartialMovePrototype.MaxOperations)
            {
                plan.Budget.Exceeded = true;
                return false;
            }

            // При обязательном отказе весь план отбрасывается вместе с резервами.
            var cosmetic = effect is MartialPlaySound or MartialPopup or MartialEmote;
            var candidate = effect.Required || cosmetic ? plan : plan.Copy();
            if (PrepareEffect(effect, input, style, candidate, depth))
            {
                if (candidate != plan)
                    plan.Accept(candidate);
            }
            else if (effect.Required && !cosmetic)
            {
                Log.Debug("Martial effect {Effect} failed preparation for {User}", effect.GetType().Name, input.User);
                return false;
            }
        }
        return true;
    }

    private bool PrepareEffect(MartialEffect effect, in MartialActionContext input,
        ProtoId<MartialArtPrototype> style, ExecutionPlan plan, int depth)
    {
        var matches = _evaluation.Matches(effect.Conditions, input);
        if (effect is MartialBranch branch)
        {
            var selected = matches && (branch.Flag == null || plan.Flags.Contains(branch.Flag)) ? branch.Then : branch.Else;
            return PrepareEffects(selected, input, style, plan, depth + 1);
        }
        if (!matches)
            return false;
        if (effect is MartialRunSet run)
            return _styles.Catalog.Sets.TryGetValue(run.Set, out var set) && _evaluation.Matches(set.Conditions, input)
                && PrepareEffects(set.Effects, input, style, plan, depth + 1);
        if (effect is MartialSetFlag flag)
        {
            if (flag.Value)
                plan.Flags.Add(flag.Flag);
            else
                plan.Flags.Remove(flag.Flag);
            return true;
        }
        if (MartialEvaluationSystem.Subject(effect.Subject, input) is not { } uid || TerminatingOrDeleted(uid))
            return false;

        var operation = new PreparedOperation(effect, uid) { Source = plan.Source };
        if (effect is not (MartialPlaySound or MartialPopup or MartialEmote))
        {
            if (!_operations.TryGetValue(effect.GetType(), out var handler))
            {
                Log.Warning("Unsupported martial effect {Effect}", effect.GetType().Name);
                return false;
            }
            if (!handler.Prepare(operation, input, style, plan))
                return false;
            if (effect is MartialDamage damage && plan.Packet != null)
            {
                // До брони дополняем копию исходного пакета без второго вызова системы урона.
                var old = plan.Packet.DamageDict.GetValueOrDefault(damage.DamageType);
                FixedPoint2 bonus = operation.Amount;
                if ((long) old.Value + bonus.Value > FixedPoint2.MaxValue.Value)
                    return false;
                plan.Packet.DamageDict[damage.DamageType] = old + bonus;
                return true;
            }
            operation.Apply = handler.Apply;
        }
        plan.Operations.Add(operation);
        return true;
    }

    private delegate bool PrepareOperation(PreparedOperation op, in MartialActionContext input,
        ProtoId<MartialArtPrototype> style, ExecutionPlan plan);

    private bool PrepareModifier(PreparedOperation op, in MartialActionContext input,
        ProtoId<MartialArtPrototype> style, ExecutionPlan plan)
    {
        var apply = (MartialApplyModifier) op.Effect;
        if (!_styles.Catalog.Modifiers.TryGetValue(apply.Modifier, out var modifier))
            return false;

        op.Source = plan.Source with { SourceId = apply.SourceId };
        var key = (op.Subject, apply.Modifier, op.Source);
        if (!plan.ModifierStacks.TryGetValue(key, out var stacks))
            stacks = _modifiers.GetStacks(op.Subject, op.Source, style, apply.Modifier);

        if (!_evaluation.TryCalculate(modifier.Value, input, out op.Amount, stacks, plan.Power)
            || !_modifiers.CanApply(op.Subject, op.Source, style, apply.Modifier, op.Amount))
            return false;

        plan.LastStacks[op.Subject] = plan.ModifierStacks[key] = modifier.Stacking switch
        {
            MartialStacking.Stack => Math.Min(stacks, modifier.MaxStacks - 1) + 1,
            MartialStacking.Independent => stacks + 1,
            _ => 1,
        };
        return true;
    }

    private bool PrepareDamage(PreparedOperation op, in MartialActionContext input,
        ProtoId<MartialArtPrototype> style, ExecutionPlan plan)
    {
        var uid = op.Subject;
        var damage = (MartialDamage)op.Effect;
        return HasComp<DamageableComponent>(uid) && Calculate(damage.Amount, input, op, plan)
            && op.Amount >= 0 && op.Amount < FixedPoint2.MaxValue.Float();
    }

    private bool PrepareKnockdown(PreparedOperation op, in MartialActionContext input,
        ProtoId<MartialArtPrototype> style, ExecutionPlan plan)
    {
        var uid = op.Subject;
        var knockdown = (MartialKnockdown)op.Effect;
        TimeSpan? time = TimeSpan.FromSeconds(knockdown.Duration);
        var autoStand = knockdown.AutoStand;
        var drop = knockdown.DropItems;
        return _stun.CanKnockdown(uid, ref time, ref autoStand, ref drop)
            && (HasComp<CrawlerComponent>(uid) || _statuses.CanAddStatusEffect(uid, SharedStunSystem.StunId));
    }

    private bool PrepareStun(PreparedOperation op, in MartialActionContext input,
        ProtoId<MartialArtPrototype> style, ExecutionPlan plan)
    {
        var uid = op.Subject;
        return _statuses.CanAddStatusEffect(uid, SharedStunSystem.StunId);
    }

    private bool PrepareSleep(PreparedOperation op, in MartialActionContext input,
        ProtoId<MartialArtPrototype> style, ExecutionPlan plan)
    {
        var uid = op.Subject;
        return _sleeping.CanForceSleeping(uid)
            && TryReserveStatus(uid, SleepingSystem.StatusEffectForcedSleeping, input.User, style, plan);
    }

    private bool PrepareTimedStatus(PreparedOperation op, in MartialActionContext input,
        ProtoId<MartialArtPrototype> style, ExecutionPlan plan)
    {
        var uid = op.Subject;
        var apply = (MartialApplyStatus)op.Effect;
        return TryReserveStatus(uid, apply.Status, input.User, style, plan);
    }

    private bool PrepareRemoveStatus(PreparedOperation op, in MartialActionContext input,
        ProtoId<MartialArtPrototype> style, ExecutionPlan plan)
    {
        var uid = op.Subject;
        var remove = (MartialRemoveStatus)op.Effect;
        if (plan.RemovedStatuses.Contains((uid, remove.Status))
            || !plan.Statuses.Contains((uid, remove.Status)) && !OwnsStatus(uid, remove.Status, input.User, style))
            return false;
        plan.RemovedStatuses.Add((uid, remove.Status));
        return true;
    }

    private bool PrepareStand(PreparedOperation op, in MartialActionContext input,
        ProtoId<MartialArtPrototype> style, ExecutionPlan plan)
    {
        var uid = op.Subject;
        return _stun.CanRecoverStanding(uid);
    }

    private bool PrepareSetGrabStage(PreparedOperation op, in MartialActionContext input,
        ProtoId<MartialArtPrototype> style, ExecutionPlan plan)
    {
        var uid = op.Subject;
        var stage = (MartialSetGrabStage)op.Effect;
        if (plan.Released.Contains(uid) || !_grab.CanTightenGrab(input.User, uid, stage.Stage))
            return false;
        var previous = plan.Stages.GetValueOrDefault(uid, Comp<SunriseGrabbedComponent>(uid).Stage);
        if (stage.Stage <= previous)
            return false;
        if (stage.Stage == SunriseGrabStage.Suffocate)
        {
            var freeHands = plan.FreeHands.GetValueOrDefault(input.User, _hands.CountFreeHands(input.User));
            if (freeHands <= 0)
                return false;
            plan.FreeHands[input.User] = freeHands - 1;
        }
        plan.Stages[uid] = stage.Stage;
        return true;
    }

    private bool PrepareReleaseGrab(PreparedOperation op, in MartialActionContext input,
        ProtoId<MartialArtPrototype> style, ExecutionPlan plan)
    {
        var uid = op.Subject;
        if (plan.Released.Contains(uid) || _actions.HeldTarget(input.User) != uid)
            return false;
        var stop = new AttemptStopPullingEvent(input.User);
        RaiseLocalEvent(uid, ref stop);
        if (stop.Cancelled)
            return false;
        plan.Released.Add(uid);
        return true;
    }

    private bool PrepareThrow(PreparedOperation op, in MartialActionContext input,
        ProtoId<MartialArtPrototype> style, ExecutionPlan plan)
    {
        var uid = op.Subject;
        var throwing = (MartialThrow)op.Effect;
        op.Direction = ThrowDirection(uid, input.User, throwing);
        if (!_grab.CanCombatThrow(input.User, uid, op.Direction, ThrowSettings(throwing), out _,
                plan.Released.Contains(uid), plan.Stages.TryGetValue(uid, out var plannedStage) ? plannedStage : null))
            return false;
        plan.Released.Add(uid);
        return true;
    }

    private bool PrepareStopSprint(PreparedOperation op, in MartialActionContext input,
        ProtoId<MartialArtPrototype> style, ExecutionPlan plan)
    {
        var uid = op.Subject;
        return HasComp<InputMoverComponent>(uid);
    }

    private bool PrepareAddCounter(PreparedOperation op, in MartialActionContext input,
        ProtoId<MartialArtPrototype> style, ExecutionPlan plan)
    {
        var uid = op.Subject;
        var counter = (MartialAddCounter)op.Effect;
        return CounterPartner(uid, counter.Scope, input, out op.Partner) && Calculate(counter.Amount, input, op, plan);
    }

    private bool PrepareResetCounter(PreparedOperation op, in MartialActionContext input,
        ProtoId<MartialArtPrototype> style, ExecutionPlan plan)
    {
        var uid = op.Subject;
        var counter = (MartialResetCounter)op.Effect;
        return CounterPartner(uid, counter.Scope, input, out op.Partner);
    }

    private bool PrepareStamina(PreparedOperation op, in MartialActionContext input,
        ProtoId<MartialArtPrototype> style, ExecutionPlan plan)
    {
        var effect = (MartialStaminaEffect)op.Effect;
        if (!TryComp<StaminaComponent>(op.Subject, out var stamina) || !Calculate(effect.Amount, input, op, plan)
            || op.Amount < 0)
            return false;
        if (effect.FractionOfThreshold)
            op.Amount *= stamina.CritThreshold;
        if (!float.IsFinite(op.Amount))
            return false;

        var projected = plan.Stamina.GetValueOrDefault(op.Subject,
            new(MathF.Max(0, stamina.CritThreshold - _stamina.GetStaminaDamage(op.Subject, stamina)), stamina.Critical));
        if (effect is MartialSpendStamina && op.Amount > 0 && (projected.Critical || op.Amount >= projected.Remaining))
            return false;
        var remaining = effect is MartialRestoreStamina
            ? MathF.Min(stamina.CritThreshold, projected.Remaining + op.Amount)
            : MathF.Max(0, projected.Remaining - op.Amount);
        plan.Stamina[op.Subject] = new(remaining, remaining <= 0);
        return true;
    }

    private bool PrepareItem(PreparedOperation op, in MartialActionContext input,
        ProtoId<MartialArtPrototype> style, ExecutionPlan plan)
    {
        if (!_hands.TryGetActiveItem(op.Subject, out var item) || HasComp<VirtualItemComponent>(item)
            || !plan.Items.Add(item.Value) || !_hands.CanDrop(op.Subject, item.Value, checkActionBlocker: false))
            return false;
        op.Item = item.Value;
        if (op.Effect is not MartialTransferItem transfer)
            return true;
        if (MartialEvaluationSystem.Subject(transfer.Recipient, input) is not { } recipient || recipient == op.Subject
            || TerminatingOrDeleted(recipient) || !_interaction.InRangeUnobstructed(op.Subject, recipient)
            || !_hands.CanPickupAnyHand(recipient, item.Value))
            return false;
        var free = plan.FreeHands.GetValueOrDefault(recipient, _hands.CountFreeHands(recipient));
        if (free <= 0)
            return false;
        plan.FreeHands[recipient] = free - 1;
        op.Partner = recipient;
        return true;
    }

    private bool TryReserveStatus(EntityUid uid, EntProtoId status, EntityUid user, ProtoId<MartialArtPrototype> style,
        ExecutionPlan plan)
    {
        // Удаление статуса отложенное: повторное наложение в том же плане не должно обновить удаляемую сущность.
        if (plan.RemovedStatuses.Contains((uid, status)))
            return false;
        if (!plan.Statuses.Add((uid, status)))
            return true;
        return (!_statuses.HasStatusEffect(uid, status) || OwnsStatus(uid, status, user, style))
            && _statuses.CanAddStatusEffect(uid, status);
    }

    private bool Calculate(MartialValue value, in MartialActionContext input, PreparedOperation operation, ExecutionPlan plan)
        => _evaluation.TryCalculate(value, input, out operation.Amount,
            plan.LastStacks.GetValueOrDefault(operation.Subject), plan.Power);

    private bool CounterPartner(EntityUid owner, MartialScope scope, in MartialActionContext input,
        out EntityUid? partner)
    {
        partner = null;
        if (scope != MartialScope.Pair)
            return true;
        if (input.Target is not { } target || target == input.User || owner != input.User && owner != target)
            return false;
        partner = owner == input.User ? target : input.User;
        return !TerminatingOrDeleted(partner.Value);
    }

    private Vector2 ThrowDirection(EntityUid uid, EntityUid user, MartialThrow effect)
    {
        var source = _transform.GetMapCoordinates(user);
        var target = _transform.GetMapCoordinates(uid);
        if (source.MapId != target.MapId)
            return Vector2.Zero;
        var direction = effect.AlongFacing ? Vector2.Zero : target.Position - source.Position;
        if (direction.LengthSquared() < 0.0001f)
            direction = _transform.GetWorldRotation(user).ToWorldVec();
        return direction.LengthSquared() < 0.0001f ? Vector2.Zero : Vector2.Normalize(direction) * effect.Distance;
    }

    private static SunriseCombatThrowSettings ThrowSettings(MartialThrow effect)
        => new(effect.Distance, effect.Speed, effect.RequireGrab, effect.ScaleByMass);

    private sealed class PreparationBudget
    {
        public int Visited;
        public bool Exceeded;
    }

    private sealed class ExecutionPlan
    {
        public required MartialSourceKey Source;
        public DamageSpecifier? Packet;
        public Dictionary<(EntityUid, ProtoId<MartialModifierPrototype>, MartialSourceKey), int> ModifierStacks = new();
        public Dictionary<EntityUid, int> LastStacks = new();
        public float Power = 1;
        public PreparationBudget Budget = new();
        public List<PreparedOperation> Operations = new();
        public HashSet<string> Flags = new();
        public Dictionary<EntityUid, StaminaProjection> Stamina = new();
        public HashSet<EntityUid> Released = new();
        public Dictionary<EntityUid, SunriseGrabStage> Stages = new();
        public HashSet<EntityUid> Items = new();
        public Dictionary<EntityUid, int> FreeHands = new();
        public HashSet<(EntityUid, EntProtoId)> Statuses = new();
        public HashSet<(EntityUid, EntProtoId)> RemovedStatuses = new();

        public ExecutionPlan Copy() => new()
        {
            Source = Source,
            Packet = Packet == null ? null : new DamageSpecifier(Packet),
            ModifierStacks = new(ModifierStacks),
            LastStacks = new(LastStacks),
            Power = Power,
            Budget = Budget,
            Operations = new(Operations),
            Flags = new(Flags),
            Stamina = new(Stamina),
            Released = new(Released),
            Stages = new(Stages),
            Items = new(Items),
            FreeHands = new(FreeHands),
            Statuses = new(Statuses),
            RemovedStatuses = new(RemovedStatuses),
        };

        public void Accept(ExecutionPlan other)
        {
            Packet = other.Packet;
            ModifierStacks = other.ModifierStacks;
            LastStacks = other.LastStacks;
            Operations = other.Operations;
            Flags = other.Flags;
            Stamina = other.Stamina;
            Released = other.Released;
            Stages = other.Stages;
            Items = other.Items;
            FreeHands = other.FreeHands;
            Statuses = other.Statuses;
            RemovedStatuses = other.RemovedStatuses;
        }
    }

    private sealed class PreparedOperation(MartialEffect effect, EntityUid subject)
    {
        public readonly MartialEffect Effect = effect;
        public ApplyOperation? Apply;
        public readonly EntityUid Subject = subject;
        public MartialSourceKey Source;
        public float Amount;
        public EntityUid? Item;
        public EntityUid? Partner;
        public Vector2 Direction;
    }

    private readonly record struct StaminaProjection(float Remaining, bool Critical);
}
