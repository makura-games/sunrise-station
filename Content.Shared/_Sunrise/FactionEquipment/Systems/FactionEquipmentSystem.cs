using System.Linq;
using Content.Shared._Sunrise.Disguise;
using Content.Shared._Sunrise.FactionEquipment.Components;
using Content.Shared.Chat;
using Content.Shared.Damage;
using Content.Shared.Damage.Systems;
using Content.Shared.Flash;
using Content.Shared.FixedPoint;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction.Events;
using Content.Shared.Inventory.Events;
using Content.Shared.Item;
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

    public override void Initialize()
    {
        base.Initialize();

        // Защита от дружественного огня между членами одной фракции
        SubscribeLocalEvent<FactionMemberComponent, AttackAttemptEvent>(OnAttackAttempt);

        // Ограничения на использование экипировки
        SubscribeLocalEvent<RestrictedFactionEquipmentComponent, GettingPickedUpAttemptEvent>(OnPickupAttempt);
        SubscribeLocalEvent<RestrictedFactionEquipmentComponent, BeingEquippedAttemptEvent>(OnEquippedAttempt);
        SubscribeLocalEvent<RestrictedFactionEquipmentComponent, UseInHandEvent>(OnUseInHand);
        SubscribeLocalEvent<RestrictedFactionEquipmentComponent, AttemptMeleeEvent>(OnMeleeAttempt);
        SubscribeLocalEvent<RestrictedFactionEquipmentComponent, AttemptShootEvent>(OnShootAttempt);
    }

    private void OnAttackAttempt(Entity<FactionMemberComponent> ent, ref AttackAttemptEvent args)
    {
        if (args.Target is not { } target)
            return;

        if (args.Weapon != null && args.Weapon.Value.Comp.Damage.GetTotal() == FixedPoint2.Zero)
            return;

        if (!TryComp<FactionMemberComponent>(target, out var targetMember))
            return;

        if (!ent.Comp.PreventFriendlyFire || !targetMember.PreventFriendlyFire)
            return;

        // Проверяем пересечение фракций
        if (!ent.Comp.Factions.Overlaps(targetMember.Factions))
            return;

        args.Cancel();

        if (target == ent.Comp.LastAttackedEntity && !(_timing.CurTime > ent.Comp.NextPopupTime))
            return;

        _popup.PopupEntity(Loc.GetString(ent.Comp.FriendlyFirePopup, ("entity", target)), ent, ent);
        ent.Comp.NextPopupTime = _timing.CurTime + ent.Comp.PopupCooldown;
        ent.Comp.LastAttackedEntity = target;
    }

    private void OnPickupAttempt(Entity<RestrictedFactionEquipmentComponent> ent, ref GettingPickedUpAttemptEvent args)
    {
        if (!CanUseEquipment(ent, args.User, quiet: !args.ShowPopup))
        {
            args.Cancel();
            ApplyPenalty(ent, args.User);
        }
    }

    private void OnEquippedAttempt(Entity<RestrictedFactionEquipmentComponent> ent, ref BeingEquippedAttemptEvent args)
    {
        if (!CanUseEquipment(ent, args.EquipTarget))
        {
            args.Cancel();
            ApplyPenalty(ent, args.EquipTarget);
        }
    }

    private void OnUseInHand(Entity<RestrictedFactionEquipmentComponent> ent, ref UseInHandEvent args)
    {
        if (args.Handled)
            return;

        if (!CanUseEquipment(ent, args.User))
        {
            args.Handled = true;
            ApplyPenalty(ent, args.User);
        }
    }

    private void OnMeleeAttempt(Entity<RestrictedFactionEquipmentComponent> ent, ref AttemptMeleeEvent args)
    {
        if (args.Cancelled)
            return;

        if (!CanUseEquipment(ent, args.User))
        {
            args.Cancelled = true;

            if (ent.Comp.SelfHitOnAttack)
            {
                if (!_net.IsClient)
                {
                    if (TryComp<MeleeWeaponComponent>(ent.Owner, out var melee))
                    {
                        _damageable.TryChangeDamage(args.User, melee.Damage, origin: ent.Owner);
                    }
                    else if (ent.Comp.PenaltyDamage != null)
                    {
                        _damageable.TryChangeDamage(args.User, ent.Comp.PenaltyDamage, origin: ent.Owner);
                    }

                    _hands.TryDrop(args.User, ent.Owner);

                    var stunDuration = ent.Comp.KnockdownDuration > TimeSpan.Zero
                        ? ent.Comp.KnockdownDuration
                        : TimeSpan.FromSeconds(5);
                    _stun.TryKnockdown(args.User, stunDuration, force: true);

                    _chat.TryEmoteWithChat(args.User, "Scream");
                    _popup.PopupEntity(Loc.GetString("clockwork-weapon-self-hit", ("item", ent.Owner)), args.User, args.User);
                }
            }
            else
            {
                args.Message = Loc.GetString(ent.Comp.PenaltyPopup);
                ApplyPenalty(ent, args.User);
            }
        }
    }

    private void OnShootAttempt(Entity<RestrictedFactionEquipmentComponent> ent, ref AttemptShootEvent args)
    {
        if (args.Cancelled)
            return;

        if (!CanUseEquipment(ent, args.User))
        {
            args.Cancelled = true;
            args.Message = Loc.GetString(ent.Comp.PenaltyPopup);
            ApplyPenalty(ent, args.User);
        }
    }

    public bool CanUseEquipment(Entity<RestrictedFactionEquipmentComponent> ent, EntityUid user, bool quiet = false)
    {
        // Замаскированный предмет (например, плита в облике плюшки) не выдаёт себя и не бьёт током.
        if (_disguise.IsDisguised(ent.Owner))
            return true;

        if (_whitelist.IsValid(ent.Comp.AllowedUsers, user))
            return true;

        if (!quiet)
            _popup.PopupClient(Loc.GetString(ent.Comp.PenaltyPopup, ("item", ent.Owner)), user, user);

        return false;
    }

    public bool IsHostileUser(Entity<RestrictedFactionEquipmentComponent> ent, EntityUid user)
    {
        if (ent.Comp.HostileUsers != null && _whitelist.IsValid(ent.Comp.HostileUsers, user))
            return true;

        foreach (var hostileFaction in ent.Comp.HostileFactions)
        {
            if (_npcFaction.IsMember(user, hostileFaction))
                return true;

            if (TryComp<FactionMemberComponent>(user, out var member) && member.Factions.Contains(hostileFaction))
                return true;
        }

        return false;
    }

    public void ApplyPenalty(Entity<RestrictedFactionEquipmentComponent> ent, EntityUid user)
    {
        // Применяем штрафы только на сервере
        if (_net.IsClient)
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

        var isHostile = IsHostileUser(ent, user);

        if (isHostile)
        {
            var hostileMsg = ent.Comp.HostilePopupMessage ?? ent.Comp.PenaltyPopup;
            _popup.PopupEntity(Loc.GetString(hostileMsg, ("item", ent.Owner)), user, user);

            _chat.TryEmoteWithChat(user, "Scream");

            var damage = ent.Comp.HostileDamage ??
                (ent.Comp.PenaltyDamage != null ? ent.Comp.PenaltyDamage * ent.Comp.HostileDamageMultiplier : null);

            if (damage != null)
                _damageable.TryChangeDamage(user, damage, origin: ent.Owner);

            if (ent.Comp.HostileFireStacks > 0 || ent.Comp.IgniteHostile)
            {
                var stacks = ent.Comp.HostileFireStacks > 0 ? ent.Comp.HostileFireStacks : 3f;
                RaiseLocalEvent(new IgniteFactionEquipmentHostileEvent(user, stacks, ent.Owner));
            }

            if (ent.Comp.DropOnFail)
                _hands.TryDrop(user, ent.Owner);

            return;
        }

        // Обычный не-член фракции (попап уже показан в CanUseEquipment, если включён).
        if (ent.Comp.PenaltyDamage != null)
            _damageable.TryChangeDamage(user, ent.Comp.PenaltyDamage, origin: ent.Owner);

        if (ent.Comp.KnockdownDuration > TimeSpan.Zero)
            _stun.TryKnockdown(user, ent.Comp.KnockdownDuration, force: true);

        if (ent.Comp.StutterDuration > TimeSpan.Zero)
            _stutter.DoStutter(user, ent.Comp.StutterDuration, refresh: true);

        if (ent.Comp.VomitNonMember)
            _vomit.Vomit(user);

        if (ent.Comp.FlashNonMember)
            _flash.Flash(user, ent.Owner, ent.Owner, TimeSpan.FromSeconds(4), 0.8f);

        if (ent.Comp.DropOnFail)
            _hands.TryDrop(user, ent.Owner);
    }
}
