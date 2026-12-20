using System.Linq;
using Content.Shared._Sunrise.ClockworkCult.Components;
using Content.Shared._Sunrise.ClockworkCult.ItemEnchant;
using Content.Shared._Sunrise.Disguise;
using Content.Shared._Sunrise.FactionEquipment;
using Content.Shared._Sunrise.FactionEquipment.Systems;
using Content.Shared.Clothing.Components;
using Content.Shared.Damage;
using Content.Shared.Damage.Systems;
using Content.Shared.Flash;
using Content.Shared.GameTicking;
using Content.Shared.Hands;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Humanoid;
using Content.Shared.Interaction;
using Content.Shared.Interaction.Events;
using Content.Shared.Inventory;
using Content.Shared.Inventory.Events;
using Content.Shared.Jittering;
using Content.Shared.Medical;
using Content.Shared.NPC.Prototypes;
using Content.Shared.NPC.Systems;
using Content.Shared.Popups;
using Content.Shared.Projectiles;
using Content.Shared.Speech.EntitySystems;
using Content.Shared.StatusEffectNew;
using Content.Shared.Stunnable;
using Content.Shared.Weapons.Melee.Events;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;

namespace Content.Shared._Sunrise.ClockworkCult.Arsenal;

/// <summary>Отделяет перенос вещей Ратвара от попытки применить их против воли культа.</summary>
public sealed partial class ClockworkOutsiderReactionSystem : EntitySystem
{
    private static readonly ProtoId<NpcFactionPrototype> BloodCultFaction = "BloodCult";

    [Dependency] private INetManager _net = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private SharedProjectileSystem _projectile = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedStunSystem _stun = default!;
    [Dependency] private StatusEffectsSystem _status = default!;
    [Dependency] private SharedJitteringSystem _jitter = default!;
    [Dependency] private StutteringSystem _stutter = default!;
    [Dependency] private DamageableSystem _damage = default!;
    [Dependency] private SharedFlashSystem _flash = default!;
    [Dependency] private VomitSystem _vomit = default!;
    [Dependency] private DisguiseSystem _disguise = default!;
    [Dependency] private FactionMemberSystem _faction = default!;
    [Dependency] private NpcFactionSystem _npcFaction = default!;
    [Dependency] private EntityQuery<ClockworkCultistComponent> _cultists = default!;
    [Dependency] private EntityQuery<HumanoidProfileComponent> _humanoids = default!;

    private readonly Dictionary<(EntityUid Item, EntityUid User), string?> _pending = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<RoundRestartCleanupEvent>(_ => _pending.Clear());
        SubscribeLocalEvent<ClockworkOutsiderReactionComponent, GotEquippedHandEvent>(OnPickup);
        SubscribeLocalEvent<ClockworkOutsiderReactionComponent, GotEquippedEvent>(OnEquip);
        SubscribeLocalEvent<ClockworkOutsiderReactionComponent, AttemptMeleeEvent>(OnAttack);
        SubscribeLocalEvent<ClockworkOutsiderReactionComponent, UseInHandEvent>(OnUse,
            before: [typeof(ClockworkItemEnchantSystem)]);
        SubscribeLocalEvent<ClockworkOutsiderReactionComponent, ActivateInWorldEvent>(OnActivate);
        SubscribeLocalEvent<ClockworkOutsiderReactionComponent, AfterInteractEvent>(OnSlabInteract,
            before: [typeof(ClockworkItemEnchantSystem)]);
    }

    private void OnPickup(Entity<ClockworkOutsiderReactionComponent> item, ref GotEquippedHandEvent args)
    {
        TryReact(item.AsNullable(), args.User, ClockworkItemAction.Pickup);
    }

    private void OnEquip(Entity<ClockworkOutsiderReactionComponent> item, ref GotEquippedEvent args)
    {
        TryReact(item.AsNullable(), args.EquipTarget, ClockworkItemAction.Equip, args.Slot);
    }

    private void OnAttack(Entity<ClockworkOutsiderReactionComponent> item, ref AttemptMeleeEvent args)
    {
        if (!args.Cancelled && TryReact(item.AsNullable(), args.User, ClockworkItemAction.Attack))
            args.Cancelled = true;
    }

    private void OnUse(Entity<ClockworkOutsiderReactionComponent> item, ref UseInHandEvent args)
    {
        if (!args.Handled && TryReact(item.AsNullable(), args.User, ClockworkItemAction.Activate))
            args.Handled = true;
    }

    private void OnActivate(Entity<ClockworkOutsiderReactionComponent> item, ref ActivateInWorldEvent args)
    {
        if (!args.Handled && TryReact(item.AsNullable(), args.User, ClockworkItemAction.Activate))
            args.Handled = true;
    }

    private void OnSlabInteract(Entity<ClockworkOutsiderReactionComponent> item, ref AfterInteractEvent args)
    {
        if (!args.Handled && item.Comp.Reaction == ClockworkReaction.Slab &&
            TryReact(item.AsNullable(), args.User, ClockworkItemAction.Activate))
            args.Handled = true;
    }

    public bool CanReact(Entity<ClockworkOutsiderReactionComponent?> item, EntityUid user,
        ClockworkItemAction action, string? slot = null, bool quiet = false)
    {
        if (!Resolve(item, ref item.Comp, false) || _cultists.HasComp(user) || _disguise.IsDisguised(item.Owner))
            return false;

        return action switch
        {
            ClockworkItemAction.Equip => item.Comp.IsWearable && slot != null &&
                _inventory.TryGetSlotEntity(user, slot, out var worn) && worn == item.Owner,
            ClockworkItemAction.Pickup => item.Comp.Reaction != ClockworkReaction.Slab,
            ClockworkItemAction.Activate => item.Comp.Reaction is ClockworkReaction.Slab or ClockworkReaction.Shard &&
                _hands.IsHolding(user, item.Owner, out _),
            ClockworkItemAction.Attack => item.Comp.Reaction != ClockworkReaction.Pinpointer,
            _ => false,
        };
    }

    public bool TryReact(Entity<ClockworkOutsiderReactionComponent?> item, EntityUid user,
        ClockworkItemAction action, string? slot = null)
    {
        if (!CanReact(item, user, action, slot) || !Resolve(item, ref item.Comp))
            return false;

        if (_net.IsClient)
            return true;

        var reaction = item.Comp.Reaction;
        if (item.Comp.IsWearable)
        {
            if (reaction == ClockworkReaction.Hood &&
                TryComp<AttachedClothingComponent>(item, out var hood) &&
                _pending.ContainsKey((hood.AttachedUid, user)))
                return true;

            if (action != ClockworkItemAction.Attack)
                _pending[(item.Owner, user)] = slot;
            return true;
        }

        if (action == ClockworkItemAction.Pickup)
        {
            _status.TryAddStatusEffectDuration(user, item.Comp.ConfusionEffect, item.Comp.ConfusionDuration);
            _jitter.DoJitter(user, item.Comp.JitterDuration, true);
            return true;
        }

        var humanoid = _humanoids.HasComp(user);
        if (!humanoid && reaction == ClockworkReaction.Shard && action == ClockworkItemAction.Activate)
        {
            Hurt(user, item.Owner, item.Comp);
            return true;
        }

        if (!_hands.TryDrop(user, item.Owner, checkActionBlocker: false))
            return true;

        _popup.PopupEntity(Loc.GetString(reaction == ClockworkReaction.Slab
            ? "clockwork-item-nonmember-rejected"
            : "clockwork-weapon-self-hit", ("item", item.Owner)), user, user);
        if (reaction == ClockworkReaction.Slab)
        {
            _stun.TryKnockdown(user, item.Comp.KnockdownDuration, force: true);
            _stutter.DoStutter(user, item.Comp.StutterDuration, refresh: true);
        }
        else if (humanoid && reaction == ClockworkReaction.Hammer)
        {
            _stun.TryKnockdown(user, item.Comp.KnockdownDuration, force: true);
            Hurt(user, item.Owner, item.Comp);
        }
        else if (humanoid)
            _projectile.TryEmbedHeldItem((item.Owner, null), user);

        return true;
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        if (_pending.Count == 0)
            return;

        foreach (var ((item, user), slot) in _pending.ToArray())
        {
            _pending.Remove((item, user));
            if (TerminatingOrDeleted(user) || TerminatingOrDeleted(item) || _cultists.HasComp(user) ||
                !TryComp<ClockworkOutsiderReactionComponent>(item, out var reaction))
                continue;

            if (slot != null && _inventory.TryGetSlotEntity(user, slot, out var worn) && worn == item)
                _inventory.TryUnequip(user, user, slot, silent: true, force: true);
            else if (_hands.IsHolding(user, item, out _))
                _hands.TryDrop(user, item, checkActionBlocker: false);
            else
                continue;

            RejectEquipment(item, user, reaction);
        }
    }

    private void RejectEquipment(EntityUid item, EntityUid user, ClockworkOutsiderReactionComponent settings)
    {
        var hostile = _faction.IsMember(user, BloodCultFaction) || _npcFaction.IsMember(user, BloodCultFaction);
        _popup.PopupEntity(Loc.GetString(hostile ? "clockwork-item-hostile-rejected" : "clockwork-item-nonmember-rejected"), user, user);
        if (!hostile)
        {
            if (settings.Reaction == ClockworkReaction.Visor)
            {
                _flash.Flash(user, item, item, settings.FlashDuration, settings.FlashStrength);
                _stun.TryKnockdown(user, settings.KnockdownDuration, force: true);
            }
            else if (_humanoids.HasComp(user))
            {
                _vomit.Vomit(user);
                _stun.TryKnockdown(user, settings.KnockdownDuration, force: true);
            }

            return;
        }

        if (settings.Damage > 0)
            Hurt(user, item, settings);
        if (settings.FireStacks > 0)
            RaiseLocalEvent(new IgniteFactionEquipmentHostileEvent(user, settings.FireStacks, item));
    }

    private void Hurt(EntityUid user, EntityUid item, ClockworkOutsiderReactionComponent settings)
    {
        var amount = settings.MaxDamage is { } max && max > settings.Damage
            ? _random.Next(settings.Damage, max + 1)
            : settings.Damage;
        _damage.ChangeDamage(user, new DamageSpecifier { DamageDict = { [settings.DamageType] = amount } },
            origin: item, ignoreVariance: true);
    }
}

public enum ClockworkItemAction : byte
{
    Pickup,
    Equip,
    Activate,
    Attack,
}
