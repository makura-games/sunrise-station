using Content.Shared._Sunrise.Throwing.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Popups;
using Content.Shared.Projectiles;
using Content.Shared.Throwing;
using Content.Shared.Whitelist;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;

namespace Content.Shared._Sunrise.Throwing;

/// <summary>
/// Даёт подходящей по whitelist цели поймать брошенный предмет и настраивает защиту от урона и встраивания.
/// Воспроизводит звук и сообщение по результату попытки ловли.
/// </summary>
public sealed partial class AllyThrownCatchSystem : EntitySystem
{
    [Dependency] private EntityWhitelistSystem _whitelist = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private ThrownItemSystem _thrown = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private INetManager _net = default!;
    [Dependency] private EntityQuery<ThrownItemComponent> _thrownQuery = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<AllyThrownCatchComponent, ThrownDamageAttemptEvent>(OnDamageAttempt);
        SubscribeLocalEvent<AllyThrownCatchComponent, ThrowDoHitEvent>(OnDoHit,
            before: [typeof(SharedProjectileSystem)]);
    }

    private void OnDamageAttempt(Entity<AllyThrownCatchComponent> ent, ref ThrownDamageAttemptEvent args)
    {
        if (ent.Comp.PreventDamage && IsEligible((ent.Owner, ent.Comp), args.Target, args.Thrower))
            args.Cancelled = true;
    }

    private void OnDoHit(Entity<AllyThrownCatchComponent> ent, ref ThrowDoHitEvent args)
    {
        if (!IsEligible((ent.Owner, ent.Comp), args.Target, args.Component.Thrower))
            return;
        if (ent.Comp.PreventEmbedding)
            args = args with { PreventEmbedding = true };
        TryCatch((ent.Owner, ent.Comp), args.Target);
    }

    /// <summary>Проверяет только допуск к ловле; состояние рук дополнительно проверяет HandsSystem.</summary>
    public bool CanCatch(Entity<AllyThrownCatchComponent?> ent, EntityUid target, bool quiet = false)
    {
        return _thrownQuery.TryComp(ent, out var thrown) && IsEligible(ent, target, thrown.Thrower);
    }

    /// <summary>Пытается подобрать брошенный предмет в свободную руку цели и воспроизводит результат попытки.</summary>
    /// <returns>true, если предмет оказался в руке цели.</returns>
    /// <remarks>При StopBeforeCatch бросок прекращается до подбора, даже если свободной руки нет.</remarks>
    public bool TryCatch(Entity<AllyThrownCatchComponent?> ent, EntityUid target)
    {
        if (!CanCatch(ent, target) || !Resolve(ent, ref ent.Comp))
            return false;
        if (ent.Comp.StopBeforeCatch && _thrownQuery.TryComp(ent, out var activeThrow))
            _thrown.StopThrow(ent, activeThrow);
        var caught = _hands.TryPickupAnyHand(target, ent.Owner,
            checkActionBlocker: ent.Comp.CheckActionBlocker, animate: false);
        if (caught && _thrownQuery.TryComp(ent, out var thrown))
            _thrown.StopThrow(ent, thrown);
        if (_net.IsServer)
            PlayFeedback(ent.Owner, target, caught ? ent.Comp.CatchSound : ent.Comp.FailedCatchSound,
                caught ? ent.Comp.CatchPopup : ent.Comp.FailedCatchPopup);
        return caught;
    }

    private bool IsEligible(Entity<AllyThrownCatchComponent?> ent, EntityUid target, EntityUid? thrower)
    {
        return Resolve(ent, ref ent.Comp, false) && ent.Owner != target &&
               !TerminatingOrDeleted(ent.Owner) && !EntityManager.IsQueuedForDeletion(ent.Owner) &&
               !TerminatingOrDeleted(target) && !EntityManager.IsQueuedForDeletion(target) &&
               (!ent.Comp.ExcludeThrower || target != thrower) && _whitelist.IsValid(ent.Comp.Whitelist, target);
    }

    private void PlayFeedback(EntityUid item, EntityUid target, SoundSpecifier? sound, LocId? popup)
    {
        if (sound != null)
            _audio.PlayPvs(sound, target);
        if (popup is { } key)
            _popup.PopupEntity(Loc.GetString(key, ("item", item)), target, target);
    }
}
