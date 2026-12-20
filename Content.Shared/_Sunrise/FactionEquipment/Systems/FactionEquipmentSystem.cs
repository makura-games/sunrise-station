using Content.Shared._Sunrise.Disguise;
using Content.Shared._Sunrise.FactionEquipment.Components;
using Content.Shared.Chat;
using Content.Shared.Damage;
using Content.Shared.Damage.Systems;
using Content.Shared.Flash;
using Content.Shared.Hands;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction.Events;
using Content.Shared.Inventory.Events;
using Content.Shared.Medical;
using Content.Shared.NPC.Systems;
using Content.Shared.Popups;
using Content.Shared.Speech.EntitySystems;
using Content.Shared.Stunnable;
using Content.Shared.Weapons.Melee;
using Content.Shared.Weapons.Melee.Events;
using Content.Shared.Weapons.Ranged.Systems;
using Content.Shared.Whitelist;
using Robust.Shared.Network;
using Robust.Shared.Timing;

namespace Content.Shared._Sunrise.FactionEquipment.Systems;

public sealed partial class FactionEquipmentSystem : EntitySystem
{
    [Dependency] private DamageableSystem _damageable = default!;
    [Dependency] private EntityWhitelistSystem _whitelist = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private INetManager _net = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedStunSystem _stun = default!;
    [Dependency] private StutteringSystem _stutter = default!;
    [Dependency] private NpcFactionSystem _npcFaction = default!;
    [Dependency] private SharedChatSystem _chat = default!;
    [Dependency] private VomitSystem _vomit = default!;
    [Dependency] private SharedFlashSystem _flash = default!;
    [Dependency] private DisguiseSystem _disguise = default!;
    [Dependency] private FactionMemberSystem _factionMember = default!;

    [Dependency] private EntityQuery<RestrictedFactionEquipmentComponent> _restrictedQuery = default!;
    [Dependency] private EntityQuery<MeleeWeaponComponent> _meleeQuery = default!;

    private readonly List<EntityUid> _unpauseBuffer = new();

    public override void Initialize()
    {
        base.Initialize();

        InitializeHandling();

        // Ограничения на использование экипировки (без побочных эффектов в CanPickup/CanEquip для контекстного меню).
        SubscribeLocalEvent<RestrictedFactionEquipmentComponent, BeforeGettingEquippedHandEvent>(OnBeforePickup);
        SubscribeLocalEvent<RestrictedFactionEquipmentComponent, BeingEquippedAttemptEvent>(OnEquippedAttempt);
        SubscribeLocalEvent<RestrictedFactionEquipmentComponent, UseInHandEvent>(OnUseInHand);
        SubscribeLocalEvent<RestrictedFactionEquipmentComponent, AttemptMeleeEvent>(OnMeleeAttempt);
        SubscribeLocalEvent<RestrictedFactionEquipmentComponent, AttemptShootEvent>(OnShootAttempt);
        SubscribeLocalEvent<RestrictedFactionEquipmentComponent, EntityUnpausedEvent>(OnUnpaused);
    }

    private void OnBeforePickup(Entity<RestrictedFactionEquipmentComponent> ent, ref BeforeGettingEquippedHandEvent args)
    {
        if (TryRejectUse(ent, args.User))
            args.Cancelled = true;
    }

    private void OnEquippedAttempt(Entity<RestrictedFactionEquipmentComponent> ent, ref BeingEquippedAttemptEvent args)
    {
        // BeingEquippedAttemptEvent вызывается в том числе из CanEquip/контекстного меню, поэтому без штрафа.
        if (!CanUseEquipment(ent.AsNullable(), args.EquipTarget, quiet: true))
        {
            args.Reason = ent.Comp.PenaltyPopup;
            args.Cancel();
        }
    }

    private void OnUseInHand(Entity<RestrictedFactionEquipmentComponent> ent, ref UseInHandEvent args)
    {
        if (args.Handled)
            return;

        if (TryRejectUse(ent, args.User))
            args.Handled = true;
    }

    private void OnMeleeAttempt(Entity<RestrictedFactionEquipmentComponent> ent, ref AttemptMeleeEvent args)
    {
        if (args.Cancelled)
            return;

        if (TryRejectUse(ent, args.User, selfHit: ent.Comp.SelfHitOnAttack))
            args.Cancelled = true;
    }

    private void OnShootAttempt(Entity<RestrictedFactionEquipmentComponent> ent, ref AttemptShootEvent args)
    {
        if (args.Cancelled)
            return;

        if (TryRejectUse(ent, args.User))
            args.Cancelled = true;
    }

    private bool TryRejectUse(Entity<RestrictedFactionEquipmentComponent> ent, EntityUid user, bool selfHit = false)
    {
        if (CanUseEquipment(ent.AsNullable(), user, quiet: true))
            return false;

        ApplyPenalty(ent, user, selfHit: selfHit);
        return true;
    }

    public bool CanUseEquipment(Entity<RestrictedFactionEquipmentComponent?> ent, EntityUid user, bool quiet = false)
    {
        if (!_restrictedQuery.Resolve(ent, ref ent.Comp, false) || TerminatingOrDeleted(ent) || Paused(ent))
            return false;

        // Скрытые компоненты пользователей и whitelist доступны только серверу.
        if (_net.IsClient)
            return true;
        // Замаскированный предмет (например, плита в облике плюшки) не выдаёт себя и не бьёт током.
        if (_disguise.IsDisguised(ent.Owner))
            return true;

        if (_whitelist.IsValid(ent.Comp.AllowedUsers, user))
            return true;

        if (!quiet)
            _popup.PopupEntity(Loc.GetString(ent.Comp.PenaltyPopup, ("item", ent.Owner)), user, user);

        return false;
    }

    public bool IsHostileUser(Entity<RestrictedFactionEquipmentComponent> ent, EntityUid user)
    {
        if (ent.Comp.HostileUsers != null && _whitelist.IsValid(ent.Comp.HostileUsers, user))
            return true;

        foreach (var hostileFaction in ent.Comp.HostileFactions)
        {
            if (_npcFaction.IsMember(user, hostileFaction) || _factionMember.IsMember(user, hostileFaction))
                return true;
        }

        return false;
    }

    private void OnUnpaused(Entity<RestrictedFactionEquipmentComponent> ent, ref EntityUnpausedEvent args)
    {
        ent.Comp.NextPullPenaltyTime += args.PausedTime;
        _unpauseBuffer.Clear();
        foreach (var user in ent.Comp.UserPenaltyCooldowns.Keys)
            _unpauseBuffer.Add(user);

        foreach (var user in _unpauseBuffer)
            ent.Comp.UserPenaltyCooldowns[user] += args.PausedTime;
    }

    public void ApplyPenalty(Entity<RestrictedFactionEquipmentComponent> ent, EntityUid user, bool selfHit = false)
    {
        // Применяем штрафы только на сервере
        if (_net.IsClient || Paused(ent))
            return;

        var curTime = _timing.CurTime;
        if (ent.Comp.UserPenaltyCooldowns.TryGetValue(user, out var nextAllowed) && curTime < nextAllowed)
        {
            if (ent.Comp.DropOnFail)
                _hands.TryDrop(user, ent.Owner);
            return;
        }

        if (ent.Comp.UserPenaltyCooldowns.Count > 16)
        {
            var expired = new List<EntityUid>();
            foreach (var (trackedUser, expiry) in ent.Comp.UserPenaltyCooldowns)
            {
                if (Deleted(trackedUser) || curTime >= expiry)
                    expired.Add(trackedUser);
            }

            foreach (var trackedUser in expired)
                ent.Comp.UserPenaltyCooldowns.Remove(trackedUser);
        }

        ent.Comp.UserPenaltyCooldowns[user] = curTime + ent.Comp.PenaltyCooldown;

        if (selfHit)
        {
            if (_meleeQuery.TryGetComponent(ent, out var melee))
                _damageable.TryChangeDamage(user, melee.Damage, origin: ent);
            else if (ent.Comp.PenaltyDamage != null)
                _damageable.TryChangeDamage(user, ent.Comp.PenaltyDamage, origin: ent);

            if (ent.Comp.DropOnFail)
                _hands.TryDrop(user, ent);
            if (ent.Comp.KnockdownDuration > TimeSpan.Zero)
                _stun.TryKnockdown(user, ent.Comp.KnockdownDuration, force: true);
            _chat.TryEmoteWithChat(user, ent.Comp.PenaltyEmote);
            if (ent.Comp.SelfHitPopup is { } popup)
                _popup.PopupEntity(Loc.GetString(popup, ("item", ent.Owner)), user, user);
            return;
        }

        var isHostile = IsHostileUser(ent, user);

        if (isHostile)
        {
            var hostileMsg = ent.Comp.HostilePopupMessage ?? ent.Comp.PenaltyPopup;
            _popup.PopupEntity(Loc.GetString(hostileMsg, ("item", ent.Owner)), user, user);

            _chat.TryEmoteWithChat(user, ent.Comp.PenaltyEmote);

            var damage = ent.Comp.HostileDamage ??
                (ent.Comp.PenaltyDamage != null ? ent.Comp.PenaltyDamage * ent.Comp.HostileDamageMultiplier : null);

            if (damage != null)
                _damageable.TryChangeDamage(user, damage, origin: ent.Owner);

            if (ent.Comp.HostileFireStacks > 0 || ent.Comp.IgniteHostile)
            {
                var stacks = ent.Comp.HostileFireStacks > 0 ? ent.Comp.HostileFireStacks : ent.Comp.DefaultHostileFireStacks;
                RaiseLocalEvent(new IgniteFactionEquipmentHostileEvent(user, stacks, ent.Owner));
            }

            if (ent.Comp.DropOnFail)
                _hands.TryDrop(user, ent.Owner);

            return;
        }

        _popup.PopupEntity(Loc.GetString(ent.Comp.PenaltyPopup, ("item", ent.Owner)), user, user);
        if (ent.Comp.PenaltyDamage != null)
            _damageable.TryChangeDamage(user, ent.Comp.PenaltyDamage, origin: ent.Owner);

        if (ent.Comp.KnockdownDuration > TimeSpan.Zero)
            _stun.TryKnockdown(user, ent.Comp.KnockdownDuration, force: true);

        if (ent.Comp.StutterDuration > TimeSpan.Zero)
            _stutter.DoStutter(user, ent.Comp.StutterDuration, refresh: true);

        if (ent.Comp.VomitNonMember)
            _vomit.Vomit(user);

        if (ent.Comp.FlashNonMember)
            _flash.Flash(user, ent.Owner, ent.Owner, ent.Comp.FlashDuration, ent.Comp.FlashStrength);

        if (ent.Comp.DropOnFail)
            _hands.TryDrop(user, ent.Owner);
    }
}
