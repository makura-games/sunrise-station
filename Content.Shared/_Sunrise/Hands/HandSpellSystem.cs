using Content.Shared.Hands;
using Content.Shared.Hands.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Mobs;
using Content.Shared.Popups;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Network;
using Robust.Shared.Timing;

namespace Content.Shared._Sunrise.Hands;

/// <summary>
/// Общий жизненный цикл удерживаемых в руке заклинаний.
/// </summary>
public sealed partial class HandSpellSystem : EntitySystem
{
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private INetManager _net = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private IGameTiming _timing = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<HandSpellComponent, GotEquippedHandEvent>(OnEquipped);
        SubscribeLocalEvent<HandSpellComponent, GotUnequippedHandEvent>(OnUnequipped);
        SubscribeLocalEvent<HandSpellComponent, SunriseHandRemovalAttemptEvent>(OnRemovalAttempt);
        SubscribeLocalEvent<HandsComponent, MobStateChangedEvent>(OnHolderState);
        SubscribeLocalEvent<ToggleHandSpellActionEvent>(OnToggleHandSpell);
    }

    private void OnToggleHandSpell(ToggleHandSpellActionEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = TryToggleHandSpell(args.Performer, args.Prototype, args.DropHeldItem, args.NoFreeHandPopup);
    }

    private void OnEquipped(Entity<HandSpellComponent> ent, ref GotEquippedHandEvent args)
    {
        if (_timing.ApplyingState)
            return;

        if (ent.Comp.InitialHolder == null)
        {
            ent.Comp.InitialHolder = args.User;
            _hands.IsHolding(args.User, ent.Owner, out var hand);
            ent.Comp.InitialHand = hand;
            Dirty(ent);
        }
        else if (!IsActive(ent.AsNullable()))
            TryDispel(ent.AsNullable());
    }

    private void OnUnequipped(Entity<HandSpellComponent> ent, ref GotUnequippedHandEvent args)
    {
        if (_timing.ApplyingState)
            return;

        // Кровавый залп после выстрела переэкипируется через Container.Insert без смены родителя.
        if (ent.Comp.PreserveOnReequip && Transform(ent).ParentUid == ent.Comp.InitialHolder)
            return;

        TryDispel(ent.AsNullable());
    }

    private void OnRemovalAttempt(Entity<HandSpellComponent> ent, ref SunriseHandRemovalAttemptEvent args)
    {
        args.Cancelled = true;
        TryDispel(ent.AsNullable());
    }

    private void OnHolderState(Entity<HandsComponent> ent, ref MobStateChangedEvent args)
    {
        if (args.NewMobState != MobState.Dead || _timing.ApplyingState)
            return;

        foreach (var held in _hands.EnumerateHeld(ent.Owner))
        {
            if (TryComp<HandSpellComponent>(held, out var spell))
                TryDispel((held, spell));
        }
    }

    /// <summary>
    /// Проверяет возможность развеять ручное заклинание или освободить для него руку.
    /// </summary>
    public bool CanToggleHandSpell(EntityUid user, EntProtoId prototype, bool dropHeldItem = false,
        LocId? noFreeHandPopup = null, bool quiet = false)
    {
        if (TerminatingOrDeleted(user) || !HasComp<HandsComponent>(user) || HasComp<BlockHandSpellComponent>(user))
            return false;

        if (TryGetHeldSpell(user, prototype, out _) || _hands.TryGetEmptyHand(user, out _) ||
            dropHeldItem && _hands.GetActiveItem(user) != null)
            return true;

        if (!quiet && _net.IsServer && noFreeHandPopup is { } popup)
            _popup.PopupEntity(Loc.GetString(popup), user, user);
        return false;
    }

    /// <summary>
    /// Переключает заклинание в руке и удаляет призванный предмет, если его не удалось взять.
    /// </summary>
    public bool TryToggleHandSpell(EntityUid user, EntProtoId prototype, bool dropHeldItem = false,
        LocId? noFreeHandPopup = null)
    {
        if (!CanToggleHandSpell(user, prototype, dropHeldItem, noFreeHandPopup))
            return false;

        if (!_net.IsServer)
            return true;

        if (TryGetHeldSpell(user, prototype, out var held))
            return TryDispel(held);

        if (dropHeldItem && !_hands.TryGetEmptyHand(user, out _) &&
            _hands.GetActiveItem(user) is { } item &&
            !_hands.TryDrop(user, item, checkActionBlocker: false))
            return false;

        var spell = Spawn(prototype, MapCoordinates.Nullspace);
        if (_hands.TryGetEmptyHand(user, out var hand) &&
            _hands.TryPickup(user, spell, hand, animate: false))
            return true;

        QueueDel(spell);
        if (noFreeHandPopup is { } popup)
            _popup.PopupEntity(Loc.GetString(popup), user, user);
        return false;
    }

    /// <summary>
    /// Проверяет, что заклинание действует в разрешённой руке исходного владельца.
    /// </summary>
    public bool IsActive(Entity<HandSpellComponent?> ent)
    {
        return Resolve(ent, ref ent.Comp, false)
            && !ent.Comp.Dispelled
            && !TerminatingOrDeleted(ent.Owner)
            && !EntityManager.IsQueuedForDeletion(ent.Owner)
            && ent.Comp.InitialHolder is { } holder
            && !HasComp<BlockHandSpellComponent>(holder)
            && _hands.IsHolding(holder, ent.Owner, out var hand)
            && (ent.Comp.PreserveOnReequip || hand == ent.Comp.InitialHand);
    }

    /// <summary>
    /// Проверяет возможность развеять заклинание без побочных эффектов.
    /// </summary>
    public bool CanDispel(Entity<HandSpellComponent?> ent, bool quiet = false)
    {
        return Resolve(ent, ref ent.Comp, false)
            && !ent.Comp.Dispelled
            && !TerminatingOrDeleted(ent.Owner);
    }

    /// <summary>
    /// Немедленно отключает заклинание и откладывает его безопасное удаление.
    /// </summary>
    public bool TryDispel(Entity<HandSpellComponent?> ent)
    {
        if (!CanDispel(ent) || !Resolve(ent, ref ent.Comp, false))
            return false;

        ent.Comp.Dispelled = true;
        Dirty(ent);
        var ev = new HandSpellDispelledEvent(ent.Comp.InitialHolder);
        RaiseLocalEvent(ent.Owner, ref ev);
        if (_net.IsServer)
        {
            _transform.DetachEntity(ent.Owner, Transform(ent.Owner));
            QueueDel(ent.Owner);
        }
        return true;
    }

    private bool TryGetHeldSpell(EntityUid user, EntProtoId prototype, out EntityUid spell)
    {
        foreach (var held in _hands.EnumerateHeld(user))
        {
            if (Prototype(held)?.ID == prototype.Id && HasComp<HandSpellComponent>(held) && CanDispel(held))
            {
                spell = held;
                return true;
            }
        }

        spell = EntityUid.Invalid;
        return false;
    }
}
