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
    // Адаптеры применяют уже рассчитанные значения и не генерируют повторный боевой ввод.
    private bool ExecuteOperation(PreparedOperation op, in MartialActionContext input, ProtoId<MartialArtPrototype> style)
    {
        var uid = op.Subject;
        if (TerminatingOrDeleted(uid))
            return false;

        switch (op.Effect)
        {
            case MartialDamage damage:
                // Нулевая добавка и полностью поглощённый бронёй урон тоже завершают операцию.
                if (!HasComp<DamageableComponent>(uid))
                    return false;
                _damageable.TryChangeDamage(uid,
                    new DamageSpecifier { DamageDict = { [damage.DamageType] = op.Amount } }, origin: input.User);
                return true;
            case MartialStaminaDamage:
                if (!HasComp<StaminaComponent>(uid))
                    return false;
                _stamina.TakeStaminaDamage(uid, op.Amount, source: input.User, with: input.Source);
                return true;
            case MartialSpendStamina:
                return _stamina.TryChangeStaminaResource(uid, op.Amount, input.User);
            case MartialRestoreStamina:
                return _stamina.TryChangeStaminaResource(uid, -op.Amount, input.User);
            case MartialKnockdown knockdown:
                return _stun.TryKnockdown(uid, TimeSpan.FromSeconds(knockdown.Duration),
                    refresh: knockdown.Refresh, autoStand: knockdown.AutoStand, drop: knockdown.DropItems);
            case MartialStun stun:
                return stun.Refresh
                    ? _stun.TryUpdateStunDuration(uid, TimeSpan.FromSeconds(stun.Duration))
                    : _stun.TryAddStunDuration(uid, TimeSpan.FromSeconds(stun.Duration));
            case MartialParalyze paralyze:
                return paralyze.Refresh
                    ? _stun.TryUpdateParalyzeDuration(uid, TimeSpan.FromSeconds(paralyze.Duration))
                    : _stun.TryAddParalyzeDuration(uid, TimeSpan.FromSeconds(paralyze.Duration));
            case MartialSleep sleep:
                if (!ApplyStatus(uid, SleepingSystem.StatusEffectForcedSleeping, sleep, input.User, style))
                    return false;
                if (HasComp<SleepingComponent>(uid))
                    return true;
                _statuses.TryRemoveStatusEffect(uid, SleepingSystem.StatusEffectForcedSleeping);
                return false;
            case MartialApplyStatus apply:
                return ApplyStatus(uid, apply.Status, apply, input.User, style);
            case MartialRemoveStatus remove:
                return OwnsStatus(uid, remove.Status, input.User, style)
                    && _statuses.TryRemoveStatusEffect(uid, remove.Status);
            case MartialStand:
                return _stun.TryRecoverStanding(uid);
            case MartialSetGrabStage stage:
                return _grab.TryTightenGrab(input.User, uid, stage.Stage);
            case MartialReleaseGrab:
                return _actions.HeldTarget(input.User) == uid && TryComp<PullableComponent>(uid, out var pulled)
                    && _pulling.TryStopPull(uid, pulled, input.User);
            case MartialThrow throwing:
                return _grab.TryCombatThrow(input.User, uid, op.Direction, ThrowSettings(throwing));
            case MartialStopSprint:
                if (!TryComp<InputMoverComponent>(uid, out var mover))
                    return false;
                _mover.SetSprinting((uid, mover), ushort.MaxValue, walking: true);
                return true;
            case MartialDropItem:
                return op.Item is { } dropped && !TerminatingOrDeleted(dropped)
                    && _hands.TryDrop(uid, dropped, checkActionBlocker: false);
            case MartialTransferItem:
                if (op.Item is not { } item || TerminatingOrDeleted(item) || op.Partner is not { } recipient
                    || TerminatingOrDeleted(recipient) || !_hands.TryDrop(uid, item, checkActionBlocker: false))
                    return false;
                return !TerminatingOrDeleted(item) && !TerminatingOrDeleted(recipient)
                    && _interaction.InRangeUnobstructed(recipient, item)
                    && _hands.TryPickupAnyHand(recipient, item);
            case MartialAddCounter counter:
                _evaluation.AddCounter(uid, counter.Counter, op.Amount, op.Partner);
                return true;
            case MartialResetCounter counter:
                _evaluation.ResetCounter(uid, counter.Counter, op.Partner);
                return true;
            case MartialPlaySound sound:
                _audio.PlayPvs(sound.Sound, uid);
                return true;
            case MartialPopup popup:
                _popup.PopupEntity(Loc.GetString(popup.Message, ("user", input.User), ("target", uid)), uid, input.User);
                return true;
            case MartialEmote emote:
                return _chat.TryEmoteWithChat(uid, emote.Emote);
            default:
                return false;
        }
    }

    private bool OwnsStatus(EntityUid uid, EntProtoId status, EntityUid user, ProtoId<MartialArtPrototype> style)
        => _statuses.TryGetStatusEffect(uid, status, out var effect) && !TerminatingOrDeleted(effect.Value)
            && TryComp<MartialStatusSourceComponent>(effect, out var source)
            && source.User == user && source.Style == style;

    private bool ApplyStatus(EntityUid uid, EntProtoId status, MartialTimedEffect effect, EntityUid user,
        ProtoId<MartialArtPrototype> style)
    {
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
