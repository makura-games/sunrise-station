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
/// Server system for clockwork golems: brass sheet self-repair and remains spawning on death.
/// </summary>
public sealed partial class ClockworkGolemSystem : EntitySystem
{
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedStackSystem _stack = default!;
    [Dependency] private DamageableSystem _damageable = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private TagSystem _tag = default!;

    [Dependency] private EntityQuery<DamageableComponent> _damageableQuery = default!;
    [Dependency] private EntityQuery<MobStateComponent> _mobStateQuery = default!;
    [Dependency] private EntityQuery<StackComponent> _stackQuery = default!;
    [Dependency] private EntityQuery<TransformComponent> _xformQuery = default!;

    private readonly List<EntityUid> _heldBuffer = new();

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<ClockworkGolemComponent, InteractUsingEvent>(OnInteractUsing);
        SubscribeLocalEvent<ClockworkGolemComponent, ClockworkGolemHealDoAfterEvent>(OnHealDoAfter);
        SubscribeLocalEvent<ClockworkGolemComponent, MobStateChangedEvent>(OnMobStateChanged);
    }

    private void OnInteractUsing(Entity<ClockworkGolemComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled)
            return;

        if (TryStartHeal(ent, args.User, args.Used))
            args.Handled = true;
    }

    public bool TryStartHeal(Entity<ClockworkGolemComponent> golem, EntityUid user, EntityUid used)
    {
        if (!CanHeal(golem, user, used))
            return false;

        DoStartHeal(golem, user, used);
        return true;
    }

    public bool CanHeal(Entity<ClockworkGolemComponent> golem, EntityUid user, EntityUid used, bool quiet = false)
    {
        if (!_tag.HasTag(used, golem.Comp.BrassSheetTag))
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
            _damageable.GetPositiveDamage((golem.Owner, damageable)).Empty)
        {
            if (!quiet)
                _popup.PopupEntity(Loc.GetString("clockwork-golem-heal-full"), golem.Owner, user, PopupType.SmallCaution);
            return false;
        }

        return true;
    }

    private void DoStartHeal(Entity<ClockworkGolemComponent> golem, EntityUid user, EntityUid used)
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

        _doAfter.TryStartDoAfter(doAfterArgs);
    }

    private void OnHealDoAfter(Entity<ClockworkGolemComponent> ent, ref ClockworkGolemHealDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled || args.Used is not { } used)
            return;

        if (!CanHeal(ent, args.User, used))
            return;

        if (!_stackQuery.TryGetComponent(used, out var stack) || !_stack.TryUse((used, stack), ent.Comp.HealBrassCost))
            return;

        args.Handled = true;

        _damageable.HealEvenly(ent.Owner, -FixedPoint2.New(ent.Comp.HealAmount), origin: args.User);

        _popup.PopupEntity(Loc.GetString("clockwork-golem-healed"), ent.Owner, args.User);
    }

    private void OnMobStateChanged(Entity<ClockworkGolemComponent> ent, ref MobStateChangedEvent args)
    {
        if (TerminatingOrDeleted(ent.Owner))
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

        var coords = _xformQuery.GetComponent(ent.Owner).Coordinates;
        Spawn(ent.Comp.RemainsPrototype, coords);
        QueueDel(ent.Owner);
    }
}
