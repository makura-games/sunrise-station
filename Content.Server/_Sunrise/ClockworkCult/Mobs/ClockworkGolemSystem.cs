using Content.Server.Ghost.Roles.Components;
using Content.Shared.Inventory;
using Content.Shared.Mind;
using Content.Shared.Damage.Prototypes;
using Robust.Server.Player;
using Content.Shared._Sunrise.ClockworkCult;
using Content.Shared._Sunrise.ClockworkCult.Components;
using Content.Shared.Damage;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.DoAfter;
using Content.Shared.FixedPoint;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Content.Shared.Stacks;
using Content.Shared.Tag;
using Robust.Shared.Prototypes;

namespace Content.Server._Sunrise.ClockworkCult.Mobs;

/// <summary>
/// Управляет ремонтом заводных големов латунью и созданием останков при смерти.
/// </summary>
public sealed partial class ClockworkGolemSystem : EntitySystem
{
    [Dependency] private IPlayerManager _players = default!;
    [Dependency] private SharedMindSystem _mind = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedStackSystem _stack = default!;
    [Dependency] private DamageableSystem _damageable = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private TagSystem _tag = default!;

    [Dependency] private EntityQuery<DamageableComponent> _damageableQuery = default!;
    [Dependency] private EntityQuery<ClockworkGolemComponent> _golemQuery = default!;
    [Dependency] private EntityQuery<MobStateComponent> _mobStateQuery = default!;
    [Dependency] private EntityQuery<StackComponent> _stackQuery = default!;
    [Dependency] private EntityQuery<TransformComponent> _xformQuery = default!;

    private readonly List<EntityUid> _heldBuffer = new();

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<ClockworkGolemCreatedEvent>(OnGolemCreated);

        SubscribeLocalEvent<ClockworkGolemComponent, InteractUsingEvent>(OnInteractUsing);
        SubscribeLocalEvent<ClockworkGolemComponent, ClockworkGolemHealDoAfterEvent>(OnHealDoAfter);
        SubscribeLocalEvent<ClockworkGolemComponent, MobStateChangedEvent>(OnMobStateChanged);
    }

    private void OnInteractUsing(Entity<ClockworkGolemComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled)
            return;

        if (TryStartHeal(ent.AsNullable(), args.User, args.Used))
            args.Handled = true;
    }

    public bool TryStartHeal(Entity<ClockworkGolemComponent?> golem, EntityUid user, EntityUid used)
    {
        if (!CanHeal(golem, user, used))
            return false;

        if (!_golemQuery.Resolve(golem, ref golem.Comp, false))
            return false;

        return DoStartHeal((golem.Owner, golem.Comp), user, used);
    }

    public bool CanHeal(Entity<ClockworkGolemComponent?> golem, EntityUid user, EntityUid used, bool quiet = false)
    {
        if (TerminatingOrDeleted(golem.Owner) || EntityManager.IsQueuedForDeletion(golem.Owner) ||
            !_golemQuery.Resolve(golem, ref golem.Comp, false))
            return false;

        if (!HasComp<ClockworkCultistComponent>(user) || !_tag.HasTag(used, golem.Comp.BrassSheetTag))
            return false;

        if (!_mobStateQuery.TryGetComponent(golem.Owner, out var mobState) || _mobState.IsDead(golem.Owner, mobState))
            return false;

        if (!_stackQuery.TryGetComponent(used, out var stack) || stack.Count < golem.Comp.HealBrassCost)
        {
            if (!quiet)
                _popup.PopupEntity(Loc.GetString("clockwork-golem-heal-need-brass", ("count", golem.Comp.HealBrassCost)), golem.Owner, user, PopupType.SmallCaution);
            return false;
        }

        if (!_damageableQuery.TryGetComponent(golem.Owner, out var damageable) ||
            (_damageable.GetPositiveDamage((golem.Owner, damageable), "Brute").Empty &&
             _damageable.GetPositiveDamage((golem.Owner, damageable), "Burn").Empty))
        {
            if (!quiet)
                _popup.PopupEntity(Loc.GetString("clockwork-golem-heal-full"), golem.Owner, user, PopupType.SmallCaution);
            return false;
        }

        return true;
    }

    private bool DoStartHeal(Entity<ClockworkGolemComponent> golem, EntityUid user, EntityUid used)
    {
        var doAfterArgs = new DoAfterArgs(
            EntityManager,
            user,
            TimeSpan.FromSeconds(golem.Comp.HealTime),
            new ClockworkGolemHealDoAfterEvent(),
            golem.Owner,
            target: golem.Owner,
            used: used)
        {
            BreakOnMove = true,
            BreakOnDamage = true,
            NeedHand = true
        };

        return _doAfter.TryStartDoAfter(doAfterArgs);
    }

    private void OnHealDoAfter(Entity<ClockworkGolemComponent> ent, ref ClockworkGolemHealDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled || args.Used is not { } used)
            return;

        if (!CanHeal(ent.AsNullable(), args.User, used))
            return;

        if (!_stackQuery.TryGetComponent(used, out var stack) || !_stack.TryUse((used, stack), ent.Comp.HealBrassCost))
            return;

        args.Handled = true;

        HealGroup(ent, "Brute", ent.Comp.BruteHealAmount, args.User);
        HealGroup(ent, "Burn", ent.Comp.BurnHealAmount, args.User);

        _popup.PopupEntity(Loc.GetString("clockwork-golem-healed"), ent.Owner, args.User);
    }

    private void OnMobStateChanged(Entity<ClockworkGolemComponent> ent, ref MobStateChangedEvent args)
    {
        if (TerminatingOrDeleted(ent.Owner) || EntityManager.IsQueuedForDeletion(ent.Owner))
            return;

        if (args.NewMobState != MobState.Dead)
            return;

        _heldBuffer.Clear();
        foreach (var held in _hands.EnumerateHeld(ent.Owner))
            _heldBuffer.Add(held);

        foreach (var held in _heldBuffer)
        {
            _hands.TryDrop(ent.Owner, held, checkActionBlocker: false);
        }

        if (_inventory.TryGetContainerSlotEnumerator(ent.Owner, out var slots))
        {
            while (slots.MoveNext(out var slot))
                _inventory.TryUnequip(ent.Owner, ent.Owner, slot.ID, silent: true, force: true, reparent: true, checkDoafter: false);
        }

        var coords = _xformQuery.GetComponent(ent.Owner).Coordinates;
        Spawn(ent.Comp.RemainsPrototype, coords);
        QueueDel(ent.Owner);
    }

    private void OnGolemCreated(ClockworkGolemCreatedEvent args)
    {
        if (TryComp<MindComponent>(args.Mind, out var mind) &&
            mind.UserId is { } userId && _players.TryGetSessionById(userId, out _))
        {
            _mind.TransferTo(args.Mind, args.Golem, ghostCheckOverride: true);
            return;
        }

        EnsureComp<GhostTakeoverAvailableComponent>(args.Golem);
        var role = EnsureComp<GhostRoleComponent>(args.Golem);
        role.RoleName = "clockwork-golem-ghost-role-name";
        role.RoleDescription = "clockwork-golem-ghost-role-description";
        role.RoleRules = "ghost-role-information-antagonist-rules";
        role.MindRoles = ["MindRoleGhostRoleTeamAntagonist", Comp<ClockworkCultistComponent>(args.Golem).MindRoleCultistPrototypeId];
    }

    private void HealGroup(Entity<ClockworkGolemComponent> ent, ProtoId<DamageGroupPrototype> group, float amount, EntityUid user)
    {
        if (!_damageableQuery.TryGetComponent(ent, out var damageable))
            return;

        var positive = _damageable.GetPositiveDamage((ent, damageable), group);
        var remaining = FixedPoint2.New(amount);
        var healing = new DamageSpecifier();
        foreach (var (type, current) in positive.DamageDict)
        {
            var take = FixedPoint2.Min(current, remaining);
            healing.DamageDict[type] = -take;
            remaining -= take;
            if (remaining <= FixedPoint2.Zero)
                break;
        }

        _damageable.TryChangeDamage(ent.Owner, healing, ignoreResistances: true,
            interruptsDoAfters: false, origin: user, ignoreGlobalModifiers: true, ignoreVariance: true);
    }

}
