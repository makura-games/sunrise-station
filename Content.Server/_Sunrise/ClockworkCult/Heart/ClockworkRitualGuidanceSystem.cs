using Content.Server._Sunrise.ClockworkCult.GameRule;
using Content.Shared._Sunrise.ClockworkCult;
using Content.Shared._Sunrise.ClockworkCult.Components;
using Content.Shared._Sunrise.ClockworkCult.ItemEnchant;
using Content.Shared._Sunrise.Disguise;
using Content.Shared._Sunrise.ItemEnchant;
using Content.Shared._Sunrise.RadialSelector;
using Content.Shared.ActionBlocker;
using Content.Shared.GameTicking.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Mobs.Systems;
using Robust.Shared.Map;
using Robust.Shared.Timing;

namespace Content.Server._Sunrise.ClockworkCult.Heart;

/// <summary>
/// Выдаёт личное наведение к выбранной ритуальной зоне и обновляет цель при её штатной замене.
/// </summary>
public sealed partial class ClockworkRitualGuidanceSystem : EntitySystem
{
    [Dependency] private ClockworkCultRuleSystem _rules = default!;
    [Dependency] private ClockworkItemEnchantSystem _enchants = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private SharedUserInterfaceSystem _ui = default!;
    [Dependency] private RadialSelectorSystem _selector = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private ActionBlockerSystem _actionBlocker = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private DisguiseSystem _disguise = default!;
    [Dependency] private IGameTiming _timing = default!;

    private readonly Dictionary<(EntityUid Slab, EntityUid User), MenuSession> _menus = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<ClockworkSlabComponent, ClockworkRitualGuidanceRequestEvent>(OnRequest);
        SubscribeLocalEvent<ClockworkSlabComponent, ClockworkRitualGuidanceSelectionEvent>(OnSelected);
        SubscribeLocalEvent<ClockworkSlabComponent, BoundUIClosedEvent>(OnMenuClosed);
        SubscribeLocalEvent<ClockworkSlabComponent, ComponentShutdown>(OnSlabShutdown);
        SubscribeLocalEvent<ClockworkRitualGuidanceAvailabilityEvent>(OnAvailability);
        SubscribeLocalEvent<ClockworkCultRuleEndedEvent>(OnRuleEnded);
    }

    public override void Shutdown()
    {
        _menus.Clear();
        base.Shutdown();
    }

    private void OnAvailability(ref ClockworkRitualGuidanceAvailabilityEvent args)
    {
        args.Available = _rules.GetRule()?.Stage == ClockworkCultStage.NeedHeart;
    }

    private void OnRequest(Entity<ClockworkSlabComponent> ent, ref ClockworkRitualGuidanceRequestEvent args)
    {
        TryOpenMenu(ent.AsNullable(), args.User);
    }

    private void OnSelected(Entity<ClockworkSlabComponent> ent, ref ClockworkRitualGuidanceSelectionEvent args)
    {
        TrySelectZone(ent.AsNullable(), args.User, args.Token);
    }

    private void OnMenuClosed(Entity<ClockworkSlabComponent> ent, ref BoundUIClosedEvent args)
    {
        if (Equals(args.UiKey, ClockworkMagicUiKey.RitualGuidance))
            _menus.Remove((ent.Owner, args.Actor));
    }

    private void OnSlabShutdown(Entity<ClockworkSlabComponent> ent, ref ComponentShutdown args)
    {
        var remove = new List<(EntityUid Slab, EntityUid User)>();
        foreach (var key in _menus.Keys)
        {
            if (key.Slab == ent.Owner)
                remove.Add(key);
        }
        foreach (var key in remove)
            _menus.Remove(key);
    }

    private void OnRuleEnded(ClockworkCultRuleEndedEvent args)
    {
        _menus.Clear();
        var query = EntityQueryEnumerator<ClockworkRitualGuidanceComponent>();
        while (query.MoveNext(out var uid, out _))
            RemCompDeferred<ClockworkRitualGuidanceComponent>(uid);
    }

    public bool CanOpenMenu(Entity<ClockworkSlabComponent?> slab, EntityUid user, bool quiet = false)
    {
        return Resolve(slab, ref slab.Comp, false) && !TerminatingOrDeleted(slab.Owner) &&
            !EntityManager.IsQueuedForDeletion(slab.Owner) && !TerminatingOrDeleted(user) &&
            HasComp<ClockworkCultistComponent>(user) && _mobState.IsAlive(user) &&
            _actionBlocker.CanInteract(user, slab.Owner) && _hands.IsHolding(user, slab.Owner) &&
            !_disguise.IsDisguised(slab.Owner) &&
            TryComp<ActiveItemEnchantComponent>(slab.Owner, out var enchant) &&
            enchant.EnchantId == slab.Comp.RitualGuidanceEnchant && enchant.RemainingCharges > 0 &&
            _rules.GetRule()?.Stage == ClockworkCultStage.NeedHeart;
    }

    public bool TryOpenMenu(Entity<ClockworkSlabComponent?> slab, EntityUid user)
    {
        if (!CanOpenMenu(slab, user))
            return false;

        return DoOpenMenu(slab, user);
    }

    private bool DoOpenMenu(Entity<ClockworkSlabComponent?> slab, EntityUid user)
    {
        var rule = _rules.GetRule()!;
        _rules.RefreshRitualZones(rule);
        var entries = new List<RadialSelectorEntry>();
        var choices = new Dictionary<string, ZoneChoice>();
        for (var i = 0; i < rule.RitualZones.Count; i++)
        {
            var zone = rule.RitualZones[i];
            if (!_rules.IsRitualZoneAvailable(zone.Coords, rule))
                continue;
            var token = Guid.NewGuid().ToString("N");
            choices.Add(token, new ZoneChoice(i, zone.Name, zone.Coords));
            entries.Add(new RadialSelectorEntry(token, zone.Name, Icon: Comp<ClockworkSlabComponent>(slab.Owner).GuidanceIcon));
        }
        if (choices.Count == 0)
            return false;

        _menus[(slab.Owner, user)] = new MenuSession(rule, choices);
        _selector.SetPersonalEntries(slab.Owner, user, entries, ClockworkMagicUiKey.RitualGuidance);
        if (_ui.TryOpenUi(slab.Owner, ClockworkMagicUiKey.RitualGuidance, user))
            return true;
        _menus.Remove((slab.Owner, user));
        return false;
    }

    public bool CanSelectZone(Entity<ClockworkSlabComponent?> slab, EntityUid user, string token, bool quiet = false)
    {
        if (!CanOpenMenu(slab, user, quiet) || !_menus.TryGetValue((slab.Owner, user), out var menu) ||
            !menu.Choices.TryGetValue(token, out var choice) ||
            !ReferenceEquals(menu.Rule, _rules.GetRule()) || choice.Index >= menu.Rule.RitualZones.Count)
            return false;

        var current = menu.Rule.RitualZones[choice.Index];
        return current.Name == choice.Name && current.Coords == choice.Coords &&
            _rules.IsRitualZoneAvailable(current.Coords, menu.Rule);
    }

    public bool TrySelectZone(Entity<ClockworkSlabComponent?> slab, EntityUid user, string token)
    {
        if (!CanSelectZone(slab, user, token))
            return false;

        return DoSelectZone(slab, user, token);
    }

    private bool DoSelectZone(Entity<ClockworkSlabComponent?> slab, EntityUid user, string token)
    {
        var choice = _menus[(slab.Owner, user)].Choices[token];
        var rule = _menus[(slab.Owner, user)].Rule;
        EntityUid? ruleUid = null;
        var rules = EntityQueryEnumerator<ClockworkCultRuleComponent, ActiveGameRuleComponent>();
        while (rules.MoveNext(out var uid, out var candidate, out _))
        {
            if (ReferenceEquals(candidate, rule))
                ruleUid = uid;
        }
        if (ruleUid == null || !TryComp<ActiveItemEnchantComponent>(slab.Owner, out var enchant) ||
            !_enchants.DeductCharge((slab.Owner, enchant), user: user))
            return false;

        var guidance = EnsureComp<ClockworkRitualGuidanceComponent>(user);
        guidance.Rule = ruleUid.Value;
        guidance.ZoneIndex = choice.Index;
        guidance.ExpiresAt = _timing.CurTime + Comp<ClockworkSlabComponent>(slab.Owner).GuidanceDuration;
        UpdateTarget(user, guidance, rule);
        Dirty(user, guidance);
        _menus.Remove((slab.Owner, user));
        _ui.CloseUi(slab.Owner, ClockworkMagicUiKey.RitualGuidance, user);
        return true;
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        var query = EntityQueryEnumerator<ClockworkRitualGuidanceComponent>();
        while (query.MoveNext(out var uid, out var guidance))
        {
            if (Paused(uid))
                continue;
            if (_timing.CurTime >= guidance.ExpiresAt || !HasComp<ClockworkCultistComponent>(uid) ||
                !_mobState.IsAlive(uid) || !HasComp<ActiveGameRuleComponent>(guidance.Rule) ||
                !TryComp<ClockworkCultRuleComponent>(guidance.Rule, out var rule) ||
                rule.Stage != ClockworkCultStage.NeedHeart)
            {
                RemCompDeferred<ClockworkRitualGuidanceComponent>(uid);
                continue;
            }
            if (_timing.CurTime < guidance.NextUpdate)
                continue;
            guidance.NextUpdate = _timing.CurTime + Content.Shared._Sunrise.ClockworkCult.ClockworkGuidance.UpdateInterval;
            UpdateTarget(uid, guidance, rule);
            Dirty(uid, guidance);
        }
    }

    private void UpdateTarget(EntityUid user, ClockworkRitualGuidanceComponent guidance, ClockworkCultRuleComponent rule)
    {
        guidance.State = ClockworkRitualGuidanceState.Unavailable;
        if (guidance.ZoneIndex < 0 || guidance.ZoneIndex >= rule.RitualZones.Count)
            return;
        var zone = rule.RitualZones[guidance.ZoneIndex];
        if (!_rules.IsRitualZoneAvailable(zone.Coords, rule))
            return;
        guidance.Target = _transform.ToMapCoordinates(zone.Coords);
        if (Transform(user).MapID != guidance.Target.MapId)
        {
            guidance.State = ClockworkRitualGuidanceState.OtherMap;
            return;
        }
        guidance.State = _rules.IsInRitualZone(zone.Coords, Transform(user).Coordinates, rule)
            ? ClockworkRitualGuidanceState.InsideZone
            : ClockworkRitualGuidanceState.Tracking;
    }

    private sealed record ZoneChoice(int Index, string Name, EntityCoordinates Coords);
    private sealed record MenuSession(ClockworkCultRuleComponent Rule, Dictionary<string, ZoneChoice> Choices);
}
