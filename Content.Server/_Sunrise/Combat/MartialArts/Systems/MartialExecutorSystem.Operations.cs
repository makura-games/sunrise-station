using Content.Server._Sunrise.Combat.MartialArts.Components;
using Content.Shared._Sunrise.Combat.MartialArts.Effects;
using Content.Shared._Sunrise.Combat.MartialArts.Components;
using Content.Shared._Sunrise.Combat.MartialArts.Events;
using Content.Shared._Sunrise.Combat.MartialArts.Prototypes;
using Content.Shared.Bed.Sleep;
using Content.Shared.Damage;
using Content.Shared.Damage.Components;
using Content.Shared.Movement.Components;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.Stunnable;
using Robust.Shared.Prototypes;

namespace Content.Server._Sunrise.Combat.MartialArts.Systems;

public sealed partial class MartialExecutorSystem
{
    // У каждой операции свой тип направленного события. Подписки создаются один раз.
    [ByRefEvent]
    private record struct ApplyOperationEvent<T>(PreparedOperation Operation, MartialActionContext Input,
        ProtoId<MartialArtPrototype> Style) where T : MartialEffect
    {
        public bool Applied;
    }

    private delegate bool ApplyOperation(PreparedOperation op, in MartialActionContext input,
        ProtoId<MartialArtPrototype> style);

    private readonly Dictionary<Type, (PrepareOperation Prepare, ApplyOperation Apply)> _operations = new();

    private void InitializeOperations()
    {
        Register<MartialApplyModifier>(PrepareModifier, ApplyModifier);
        Register<MartialDamage>(PrepareDamage, ApplyDamage);
        Register<MartialStaminaDamage>(PrepareStamina, ApplyStaminaDamage);
        Register<MartialSpendStamina>(PrepareStamina, ApplySpendStamina);
        Register<MartialRestoreStamina>(PrepareStamina, ApplyRestoreStamina);
        Register<MartialKnockdown>(PrepareKnockdown, ApplyKnockdown);
        Register<MartialStun>(PrepareStun, ApplyStun);
        Register<MartialParalyze>(PrepareStun, ApplyParalyze);
        Register<MartialSleep>(PrepareSleep, ApplySleep);
        Register<MartialApplyStatus>(PrepareTimedStatus, ApplyTimedStatus);
        Register<MartialRemoveStatus>(PrepareRemoveStatus, ApplyRemoveStatus);
        Register<MartialStand>(PrepareStand, ApplyStand);
        Register<MartialSetGrabStage>(PrepareSetGrabStage, ApplySetGrabStage);
        Register<MartialReleaseGrab>(PrepareReleaseGrab, ApplyReleaseGrab);
        Register<MartialThrow>(PrepareThrow, ApplyThrow);
        Register<MartialStopSprint>(PrepareStopSprint, ApplyStopSprint);
        Register<MartialDropItem>(PrepareItem, ApplyDropItem);
        Register<MartialTransferItem>(PrepareItem, ApplyTransferItem);
        Register<MartialAddCounter>(PrepareAddCounter, ApplyAddCounter);
        Register<MartialResetCounter>(PrepareResetCounter, ApplyResetCounter);
    }

    private void Register<T>(PrepareOperation prepare, ApplyOperation apply) where T : MartialEffect
    {
        SubscribeLocalEvent<MartialExecutionComponent, ApplyOperationEvent<T>>(
            (Entity<MartialExecutionComponent> ent, ref ApplyOperationEvent<T> args) =>
                args.Applied = apply(args.Operation, args.Input, args.Style));
        _operations.Add(typeof(T), (prepare, Dispatch<T>));
    }

    private bool Dispatch<T>(PreparedOperation op, in MartialActionContext input,
        ProtoId<MartialArtPrototype> style) where T : MartialEffect
    {
        var ev = new ApplyOperationEvent<T>(op, input, style);
        RaiseLocalEvent(input.User, ref ev);
        return ev.Applied;
    }

    private void ShowFeedback(PreparedOperation op, in MartialActionContext input)
    {
        var uid = op.Subject;
        if (TerminatingOrDeleted(uid))
            return;

        switch (op.Effect)
        {
            case MartialPlaySound sound:
                // Сервер выбирает приём, поэтому никто из участников ещё не воспроизвёл звук.
                _audio.PlayPredicted(sound.Sound, uid, null);
                break;
            case MartialPopup popup:
                _popup.PopupEntity(Loc.GetString(popup.Message, ("user", input.User), ("target", uid)), uid);
                break;
            case MartialEmote emote:
                if (_blocker.CanEmote(uid) && _prototypes.TryIndex(emote.Emote, out var prototype)
                    && _chat.AllowedToUseEmote(uid, prototype))
                    _chat.TryEmoteWithChat(uid, emote.Emote);
                break;
        }
    }

    private bool ApplyModifier(PreparedOperation op, in MartialActionContext input, ProtoId<MartialArtPrototype> style)
        => _modifiers.TryApply(op.Subject, op.Source, style, ((MartialApplyModifier) op.Effect).Modifier, op.Amount);

    private bool ApplyDamage(PreparedOperation op, in MartialActionContext input, ProtoId<MartialArtPrototype> style)
    {
        var uid = op.Subject;
        var damage = (MartialDamage)op.Effect;
        if (!HasComp<DamageableComponent>(uid))
            return false;
        var packet = new DamageSpecifier { DamageDict = { [damage.DamageType] = op.Amount } };
        return _damageable.TryChangeDamage(uid, _modifiers.OutgoingDamage(input.User, packet), origin: input.User);
    }

    private bool ApplyStaminaDamage(PreparedOperation op, in MartialActionContext input, ProtoId<MartialArtPrototype> style)
    {
        var uid = op.Subject;
        if (!HasComp<StaminaComponent>(uid))
            return false;
        _stamina.TakeStaminaDamage(uid, op.Amount, source: input.User, with: input.Source);
        return true;
    }

    private bool ApplySpendStamina(PreparedOperation op, in MartialActionContext input, ProtoId<MartialArtPrototype> style)
    {
        var uid = op.Subject;
        return _stamina.TryChangeStaminaResource(uid, op.Amount, input.User);
    }

    private bool ApplyRestoreStamina(PreparedOperation op, in MartialActionContext input, ProtoId<MartialArtPrototype> style)
    {
        var uid = op.Subject;
        return _stamina.TryChangeStaminaResource(uid, -op.Amount, input.User);
    }

    private bool ApplyKnockdown(PreparedOperation op, in MartialActionContext input, ProtoId<MartialArtPrototype> style)
    {
        var uid = op.Subject;
        var knockdown = (MartialKnockdown)op.Effect;
        return _stun.TryKnockdown(uid, TimeSpan.FromSeconds(knockdown.Duration),
            refresh: knockdown.Refresh, autoStand: knockdown.AutoStand, drop: knockdown.DropItems);
    }

    private bool ApplyStun(PreparedOperation op, in MartialActionContext input, ProtoId<MartialArtPrototype> style)
    {
        var uid = op.Subject;
        var stun = (MartialStun)op.Effect;
        return stun.Refresh
            ? _stun.TryUpdateStunDuration(uid, TimeSpan.FromSeconds(stun.Duration))
            : _stun.TryAddStunDuration(uid, TimeSpan.FromSeconds(stun.Duration));
    }

    private bool ApplyParalyze(PreparedOperation op, in MartialActionContext input, ProtoId<MartialArtPrototype> style)
    {
        var uid = op.Subject;
        var paralyze = (MartialParalyze)op.Effect;
        return paralyze.Refresh
            ? _stun.TryUpdateParalyzeDuration(uid, TimeSpan.FromSeconds(paralyze.Duration))
            : _stun.TryAddParalyzeDuration(uid, TimeSpan.FromSeconds(paralyze.Duration));
    }

    private bool ApplySleep(PreparedOperation op, in MartialActionContext input, ProtoId<MartialArtPrototype> style)
    {
        var uid = op.Subject;
        var sleep = (MartialSleep)op.Effect;
        if (!ApplyStatus(uid, SleepingSystem.StatusEffectForcedSleeping, sleep, input.User, style, op.Source))
            return false;
        if (HasComp<SleepingComponent>(uid))
            return true;
        _statuses.TryRemoveStatusEffect(uid, SleepingSystem.StatusEffectForcedSleeping);
        return false;
    }

    private bool ApplyTimedStatus(PreparedOperation op, in MartialActionContext input, ProtoId<MartialArtPrototype> style)
    {
        var uid = op.Subject;
        var apply = (MartialApplyStatus)op.Effect;
        return ApplyStatus(uid, apply.Status, apply, input.User, style, op.Source);
    }

    private bool ApplyRemoveStatus(PreparedOperation op, in MartialActionContext input, ProtoId<MartialArtPrototype> style)
    {
        var uid = op.Subject;
        var remove = (MartialRemoveStatus)op.Effect;
        return OwnsStatus(uid, remove.Status, input.User, style)
            && _statuses.TryRemoveStatusEffect(uid, remove.Status);
    }

    private bool ApplyStand(PreparedOperation op, in MartialActionContext input, ProtoId<MartialArtPrototype> style)
    {
        var uid = op.Subject;
        return _stun.TryRecoverStanding(uid);
    }

    private bool ApplySetGrabStage(PreparedOperation op, in MartialActionContext input, ProtoId<MartialArtPrototype> style)
    {
        var uid = op.Subject;
        var stage = (MartialSetGrabStage)op.Effect;
        return _grab.TryTightenGrab(input.User, uid, stage.Stage);
    }

    private bool ApplyReleaseGrab(PreparedOperation op, in MartialActionContext input, ProtoId<MartialArtPrototype> style)
    {
        var uid = op.Subject;
        return _actions.HeldTarget(input.User) == uid && TryComp<PullableComponent>(uid, out var pulled)
            && _pulling.TryStopPull(uid, pulled, input.User);
    }

    private bool ApplyThrow(PreparedOperation op, in MartialActionContext input, ProtoId<MartialArtPrototype> style)
    {
        var uid = op.Subject;
        var throwing = (MartialThrow)op.Effect;
        return _grab.TryCombatThrow(input.User, uid, op.Direction, ThrowSettings(throwing));
    }

    private bool ApplyStopSprint(PreparedOperation op, in MartialActionContext input, ProtoId<MartialArtPrototype> style)
    {
        var uid = op.Subject;
        if (!TryComp<InputMoverComponent>(uid, out var mover))
            return false;
        _mover.SetSprinting((uid, mover), ushort.MaxValue, walking: true);
        return true;
    }

    private bool ApplyDropItem(PreparedOperation op, in MartialActionContext input, ProtoId<MartialArtPrototype> style)
    {
        var uid = op.Subject;
        return op.Item is { } dropped && !TerminatingOrDeleted(dropped)
            && _hands.TryDrop(uid, dropped, checkActionBlocker: false);
    }

    private bool ApplyTransferItem(PreparedOperation op, in MartialActionContext input, ProtoId<MartialArtPrototype> style)
    {
        var uid = op.Subject;
        if (op.Item is not { } item || TerminatingOrDeleted(item) || op.Partner is not { } recipient
            || TerminatingOrDeleted(recipient) || !_hands.IsHolding(uid, item, out _)
            || !_interaction.InRangeUnobstructed(uid, recipient) || !_hands.CanPickupAnyHand(recipient, item)
            || !_hands.TryDrop(uid, item, checkActionBlocker: false))
            return false;

        if (TerminatingOrDeleted(item))
            return false;
        if (!TerminatingOrDeleted(recipient) && _interaction.InRangeUnobstructed(recipient, item)
            && _hands.TryPickupAnyHand(recipient, item))
            return true;

        // Событие сброса могло занять последнюю руку получателя.
        if (!TerminatingOrDeleted(uid) && !TerminatingOrDeleted(item) && (MetaData(item).Flags & MetaDataFlags.InContainer) == 0)
            _hands.TryPickupAnyHand(uid, item, checkActionBlocker: false);
        return false;
    }

    private bool ApplyAddCounter(PreparedOperation op, in MartialActionContext input, ProtoId<MartialArtPrototype> style)
    {
        var uid = op.Subject;
        var counter = (MartialAddCounter)op.Effect;
        _evaluation.AddCounter(uid, counter.Counter, op.Amount, op.Partner);
        return true;
    }

    private bool ApplyResetCounter(PreparedOperation op, in MartialActionContext input, ProtoId<MartialArtPrototype> style)
    {
        var uid = op.Subject;
        var counter = (MartialResetCounter)op.Effect;
        _evaluation.ResetCounter(uid, counter.Counter, op.Partner);
        return true;
    }

    private bool OwnsStatus(EntityUid uid, EntProtoId status, EntityUid user, ProtoId<MartialArtPrototype> style)
        => _statuses.TryGetStatusEffect(uid, status, out var effect) && !TerminatingOrDeleted(effect.Value)
            && TryComp<MartialStatusSourceComponent>(effect, out var source)
            && source.User == user && source.Style == style;

    private bool ApplyStatus(EntityUid uid, EntProtoId status, MartialTimedEffect effect, EntityUid user,
        ProtoId<MartialArtPrototype> style, MartialSourceKey ability)
    {
        if (TerminatingOrDeleted(user) || TerminatingOrDeleted(uid))
            return false;
        if (_statuses.HasStatusEffect(uid, status) && !OwnsStatus(uid, status, user, style))
            return false;

        var time = TimeSpan.FromSeconds(effect.Duration);
        var wakeOnRemoval = effect is MartialSleep && !HasComp<SleepingComponent>(uid);
        EntityUid? applied;
        var success = effect.Refresh
            ? _statuses.TryUpdateStatusEffectDuration(uid, status, out applied, time)
            : _statuses.TryAddStatusEffectDuration(uid, status, out applied, time);
        if (!success || applied is not { } statusUid || TerminatingOrDeleted(statusUid))
            return false;

        var source = EnsureComp<MartialStatusSourceComponent>(statusUid);
        source.User = user;
        source.Style = style;
        source.Ability = ability;
        source.WakeOnRemoval |= wakeOnRemoval;
        if (TerminatingOrDeleted(user) || !TryComp<MartialKnowledgeComponent>(user, out var knowledge)
            || knowledge.Active != style)
        {
            QueueDel(statusUid);
            return false;
        }
        EnsureComp<MartialExecutionComponent>(user).Statuses.Add(statusUid);
        return true;
    }
}
