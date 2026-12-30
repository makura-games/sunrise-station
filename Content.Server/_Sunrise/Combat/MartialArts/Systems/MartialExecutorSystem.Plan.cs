using System.Numerics;
using Content.Shared._Sunrise.Combat;
using Content.Shared._Sunrise.Combat.MartialArts.Conditions;
using Content.Shared._Sunrise.Combat.MartialArts.Effects;
using Content.Shared._Sunrise.Combat.MartialArts.Events;
using Content.Shared._Sunrise.Combat.MartialArts.Modifiers;
using Content.Shared._Sunrise.Combat.MartialArts.Prototypes;
using Content.Shared.Bed.Sleep;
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
        if (depth > MaxDepth)
            return false;

        foreach (var effect in effects)
        {
            if (++plan.Budget.Visited > MaxOperations)
                return false;

            var candidate = plan.Copy();
            if (PrepareEffect(effect, input, style, candidate, depth))
                plan.Accept(candidate);
            else if (effect.Required)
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
            return _prototypes.TryIndex(run.Set, out var set) && _evaluation.Matches(set.Conditions, input)
                && PrepareEffects(set.Effects, input, style, plan, depth + 1);
        if (effect is MartialSetFlag flag)
        {
            if (flag.Value)
                plan.Flags.Add(flag.Flag);
            else
                plan.Flags.Remove(flag.Flag);
            return true;
        }
        if (Subject(effect.Subject, input) is not { } uid || TerminatingOrDeleted(uid))
            return false;

        var operation = new PreparedOperation(effect, uid);
        if (!PrepareOperation(operation, input, style, plan))
            return false;
        plan.Operations.Add(operation);
        return true;
    }

    private bool PrepareOperation(PreparedOperation op, in MartialActionContext input,
        ProtoId<MartialArtPrototype> style, ExecutionPlan plan)
    {
        var uid = op.Subject;
        switch (op.Effect)
        {
            case MartialDamage damage:
                return HasComp<DamageableComponent>(uid) && Calculate(damage.Amount, input, op, plan.Power)
                    && op.Amount >= 0 && op.Amount < FixedPoint2.MaxValue.Float();
            case MartialStaminaEffect stamina:
                return PrepareStamina(op, stamina, input, plan);
            case MartialKnockdown knockdown:
                TimeSpan? time = TimeSpan.FromSeconds(knockdown.Duration);
                var autoStand = knockdown.AutoStand;
                var drop = knockdown.DropItems;
                return _stun.CanKnockdown(uid, ref time, ref autoStand, ref drop)
                    && (HasComp<CrawlerComponent>(uid) || _statuses.CanAddStatusEffect(uid, SharedStunSystem.StunId));
            case MartialStun or MartialParalyze:
                return _statuses.CanAddStatusEffect(uid, SharedStunSystem.StunId);
            case MartialSleep:
                return _sleeping.CanForceSleeping(uid)
                    && CanOwnStatus(uid, SleepingSystem.StatusEffectForcedSleeping, input.User, style, plan);
            case MartialApplyStatus apply:
                return CanOwnStatus(uid, apply.Status, input.User, style, plan);
            case MartialRemoveStatus remove:
                if (plan.RemovedStatuses.Contains((uid, remove.Status))
                    || !plan.Statuses.Contains((uid, remove.Status)) && !OwnsStatus(uid, remove.Status, input.User, style))
                    return false;
                plan.RemovedStatuses.Add((uid, remove.Status));
                return true;
            case MartialStand:
                return _stun.CanRecoverStanding(uid);
            case MartialSetGrabStage stage:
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
            case MartialReleaseGrab:
                if (plan.Released.Contains(uid) || _actions.HeldTarget(input.User) != uid)
                    return false;
                var stop = new AttemptStopPullingEvent(input.User);
                RaiseLocalEvent(uid, ref stop);
                if (stop.Cancelled)
                    return false;
                plan.Released.Add(uid);
                return true;
            case MartialThrow throwing:
                op.Direction = ThrowDirection(uid, input.User, throwing);
                if (!_grab.CanCombatThrow(input.User, uid, op.Direction, ThrowSettings(throwing), out _,
                        plan.Released.Contains(uid), plan.Stages.TryGetValue(uid, out var plannedStage) ? plannedStage : null))
                    return false;
                plan.Released.Add(uid);
                return true;
            case MartialStopSprint:
                return HasComp<InputMoverComponent>(uid);
            case MartialDropItem or MartialTransferItem:
                return PrepareItem(op, input, plan);
            case MartialAddCounter counter:
                return CounterPartner(uid, counter.Scope, input, out op.Partner) && Calculate(counter.Amount, input, op, plan.Power);
            case MartialResetCounter counter:
                return CounterPartner(uid, counter.Scope, input, out op.Partner);
            case MartialPlaySound or MartialPopup:
                return true;
            case MartialEmote emote:
                return _blocker.CanEmote(uid) && _prototypes.TryIndex(emote.Emote, out var prototype)
                    && _chat.AllowedToUseEmote(uid, prototype);
            default:
                Log.Warning("Unsupported martial effect {Effect}", op.Effect.GetType().Name);
                return false;
        }
    }

    private bool PrepareStamina(PreparedOperation op, MartialStaminaEffect effect, in MartialActionContext input,
        ExecutionPlan plan)
    {
        if (!TryComp<StaminaComponent>(op.Subject, out var stamina) || !Calculate(effect.Amount, input, op, plan.Power)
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

    private bool PrepareItem(PreparedOperation op, in MartialActionContext input, ExecutionPlan plan)
    {
        if (!_hands.TryGetActiveItem(op.Subject, out var item) || HasComp<VirtualItemComponent>(item)
            || !plan.Items.Add(item.Value) || !_hands.CanDrop(op.Subject, item.Value, checkActionBlocker: false))
            return false;
        op.Item = item.Value;
        if (op.Effect is not MartialTransferItem transfer)
            return true;
        if (Subject(transfer.Recipient, input) is not { } recipient || recipient == op.Subject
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

    private bool CanOwnStatus(EntityUid uid, EntProtoId status, EntityUid user, ProtoId<MartialArtPrototype> style,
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

    private bool Calculate(MartialValue value, in MartialActionContext input, PreparedOperation operation, float power)
        => _evaluation.TryCalculate(value, input, out operation.Amount, power: power);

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

    private static EntityUid? Subject(MartialSubject subject, in MartialActionContext input)
        => subject switch
        {
            MartialSubject.User => input.User,
            MartialSubject.Target => input.Target,
            MartialSubject.Weapon when input.Source != input.User => input.Source,
            _ => null,
        };

    private sealed class PreparationBudget
    {
        public int Visited;
    }

    private sealed class ExecutionPlan
    {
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
        public readonly EntityUid Subject = subject;
        public float Amount;
        public EntityUid? Item;
        public EntityUid? Partner;
        public Vector2 Direction;
    }

    private readonly record struct StaminaProjection(float Remaining, bool Critical);
}
