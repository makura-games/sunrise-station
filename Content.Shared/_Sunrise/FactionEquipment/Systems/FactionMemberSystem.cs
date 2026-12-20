using Content.Shared._Sunrise.FactionEquipment.Components;
using Content.Shared.Damage;
using Content.Shared.FixedPoint;
using Content.Shared.Interaction.Events;
using Content.Shared.NPC.Prototypes;
using Content.Shared.Popups;
using Content.Shared.Weapons.Melee;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Shared._Sunrise.FactionEquipment.Systems;

/// <summary>
/// Управляет членством во фракциях и запретом атак ближнего боя по союзникам на сервере и клиенте.
/// </summary>
public sealed partial class FactionMemberSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private INetManager _net = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedMeleeWeaponSystem _melee = default!;

    [Dependency] private EntityQuery<FactionMemberComponent> _factionMemberQuery = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<FactionMemberComponent, AttackAttemptEvent>(OnAttackAttempt);
    }

    private void OnAttackAttempt(Entity<FactionMemberComponent> ent, ref AttackAttemptEvent args)
    {
        if (args.Cancelled)
            return;

        TryBlockFriendlyAttack(ent.AsNullable(), args);
    }

    /// <summary>Запрещает атаку союзника, сохраняя ограничение частоты уведомлений.</summary>
    public bool TryBlockFriendlyAttack(Entity<FactionMemberComponent?> ent, AttackAttemptEvent args)
    {
        if (!CanBlockFriendlyAttack(ent, args.Target, args.Weapon, quiet: true))
            return false;

        if (!_factionMemberQuery.Resolve(ent, ref ent.Comp, false))
            return false;

        args.Cancel();
        if (!ShouldShowPopup((ent.Owner, ent.Comp), args.Target))
            return true;

        ShowPopup((ent.Owner, ent.Comp), args.Target!.Value);
        ent.Comp.NextPopupTime = _timing.CurTime + ent.Comp.PopupCooldown;
        ent.Comp.LastAttackedEntity = args.Target;
        return true;
    }

    /// <summary>Проверяет защиту общей фракции в ближнем бою, не меняя состояние компонентов.</summary>
    public bool CanBlockFriendlyAttack(Entity<FactionMemberComponent?> ent,
        EntityUid? target,
        Entity<MeleeWeaponComponent>? weapon = null,
        bool quiet = false)
    {
        if (!_factionMemberQuery.Resolve(ent, ref ent.Comp, false)
            || target is not { } targetUid
            || !ent.Comp.PreventFriendlyFire
            || !_factionMemberQuery.TryGetComponent(targetUid, out var targetMember)
            || !targetMember.PreventFriendlyFire
            || !ent.Comp.Factions.Overlaps(targetMember.Factions))
            return false;

        if (weapon is { } melee)
        {
            var effectiveDamage = _melee.GetDamage(melee.Owner, ent.Owner, melee.Comp);
            if (!HasPositiveDamage(effectiveDamage))
                return false;
        }

        if (!quiet && ShouldShowPopup((ent.Owner, ent.Comp), target))
            ShowPopup((ent.Owner, ent.Comp), targetUid);

        return true;
    }

    /// <summary>Проверяет, состоит ли сущность в указанной фракции.</summary>
    public bool IsMember(EntityUid uid, ProtoId<NpcFactionPrototype> faction)
    {
        return _factionMemberQuery.TryGetComponent(uid, out var member) && member.Factions.Contains(faction);
    }

    /// <summary>Добавляет фракцию и синхронизирует изменившееся членство с клиентами.</summary>
    public bool AddFaction(Entity<FactionMemberComponent?> ent, ProtoId<NpcFactionPrototype> faction)
    {
        ent.Comp ??= EnsureComp<FactionMemberComponent>(ent);
        if (!ent.Comp.Factions.Add(faction))
            return false;

        Dirty(ent);
        return true;
    }

    /// <summary>Удаляет фракцию, сохраняя остальные; пустой компонент удаляется целиком.</summary>
    public bool RemoveFaction(Entity<FactionMemberComponent?> ent, ProtoId<NpcFactionPrototype> faction)
    {
        if (!_factionMemberQuery.Resolve(ent, ref ent.Comp, false) || !ent.Comp.Factions.Remove(faction))
            return false;

        if (ent.Comp.Factions.Count == 0)
            RemComp<FactionMemberComponent>(ent);
        else
            Dirty(ent);

        return true;
    }

    private static bool HasPositiveDamage(DamageSpecifier damage)
    {
        foreach (var value in damage.DamageDict.Values)
        {
            if (value > FixedPoint2.Zero)
                return true;
        }

        return false;
    }

    private bool ShouldShowPopup(Entity<FactionMemberComponent> ent, EntityUid? target)
    {
        return !_net.IsClient && (target != ent.Comp.LastAttackedEntity || _timing.CurTime > ent.Comp.NextPopupTime);
    }

    private void ShowPopup(Entity<FactionMemberComponent> ent, EntityUid target)
    {
        _popup.PopupEntity(Loc.GetString(ent.Comp.FriendlyFirePopup, ("entity", target)), ent, ent);
    }
}
