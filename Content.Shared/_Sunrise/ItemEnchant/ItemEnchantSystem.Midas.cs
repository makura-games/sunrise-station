using Content.Shared._Sunrise.ClockworkCult;
using Content.Shared._Sunrise.ClockworkCult.Components;
using Content.Shared._Sunrise.FactionWorkshop;
using Content.Shared._Sunrise.RadialSelector;
using Content.Shared.Access.Components;
using Content.Shared.Damage;
using Content.Shared.DoAfter;
using Content.Shared.Hands;
using Content.Shared.Humanoid;
using Content.Shared.Implants.Components;
using Content.Shared.Interaction;
using Content.Shared.Interaction.Events;
using Content.Shared.Item;
using Content.Shared.Mobs.Components;
using Content.Shared.Nuke;
using Content.Shared.Popups;
using Content.Shared.Silicons.Borgs.Components;
using Content.Shared.Silicons.StationAi;
using Content.Shared.Stacks;
using Robust.Shared.Audio;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.Shared._Sunrise.ItemEnchant;

public sealed partial class ItemEnchantSystem
{
    private static readonly EntProtoId MidasSpellPrototype = "SunriseTouchSpellMidas";
    private static readonly EntProtoId SheetBrassPrototype = "SheetBrass1";
    private static readonly EntProtoId ClockSlabPrototype = "SunriseClockworkSlab";
    private static readonly EntProtoId IntegrationCogPrototype = "SunriseIntegrationCog";
    private static readonly SoundSpecifier MidasCastSound = new SoundPathSpecifier("/Audio/Magic/cult_spell.ogg");
    private static readonly SoundSpecifier MidasSparksSound = new SoundCollectionSpecifier("sparks");

    private void InitializeMidas()
    {
        SubscribeLocalEvent<SunriseTouchSpellMidasComponent, AfterInteractEvent>(OnMidasAfterInteract);
        SubscribeLocalEvent<SunriseTouchSpellMidasComponent, DroppedEvent>(OnMidasDropped);
        SubscribeLocalEvent<SunriseTouchSpellMidasComponent, UseInHandEvent>(OnMidasUseInHand);
        SubscribeLocalEvent<SunriseTouchSpellMidasComponent, RadialSelectorSelectedMessage>(OnMidasRadialSelected);
    }

    private void OnMidasUseInHand(Entity<SunriseTouchSpellMidasComponent> ent, ref UseInHandEvent args)
    {
        if (args.Handled)
            return;

        QueueDel(ent.Owner);
        _popup.PopupClient(Loc.GetString("clockwork-midas-dispelled"), args.User, args.User);
        args.Handled = true;
    }

    private void OnMidasRadialSelected(Entity<SunriseTouchSpellMidasComponent> ent, ref RadialSelectorSelectedMessage args)
    {
        _ui.CloseUi(ent.Owner, ClockworkMagicUiKey.MidasChoice, args.Actor);

        if (!_net.IsServer)
            return;

        var selectedProto = args.SelectedId switch
        {
            "slab" => ClockSlabPrototype,
            "cog" => IntegrationCogPrototype,
            _ => (EntProtoId?)null,
        };

        if (selectedProto == null)
            return;

        var coords = _transform.GetMoverCoordinates(args.Actor);
        var spawned = Spawn(selectedProto.Value, coords);
        _hands.PickupOrDrop(args.Actor, spawned);
        _audio.PlayPvs(MidasCastSound, coords);
        _popup.PopupEntity(Loc.GetString("clockwork-midas-brass-crafted", ("item", spawned)), args.Actor, args.Actor);

        QueueDel(ent.Owner);
    }

    public void StartMidasChanneling(EntityUid user)
    {
        var cost = CalculateCost(0, user);
        if (cost > 0)
        {
            var powerEv = new GetFactionWorkshopPowerEvent("Clockwork");
            RaiseLocalEvent(ref powerEv);
            if (powerEv.UsesPower && powerEv.AvailablePower < cost)
            {
                _popup.PopupEntity(
                    Loc.GetString("clockwork-not-enough-power", ("needed", cost), ("available", powerEv.AvailablePower)),
                    user,
                    user);
                return;
            }
        }

        var delay = GetCastDelay(TimeSpan.FromSeconds(3), user);

        var ev = new ClockworkMidasDoAfterEvent();
        var doAfterArgs = new DoAfterArgs(EntityManager, user, delay, ev, user)
        {
            BreakOnMove = true,
            BreakOnDamage = true,
            NeedHand = true,
        };

        _popup.PopupEntity(Loc.GetString("clockwork-midas-channeling"), user, user);
        _doAfter.TryStartDoAfter(doAfterArgs);
    }

    private void OnMidasDoAfter(EntityUid uid, ClockworkCultistComponent comp, ClockworkMidasDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled)
            return;

        var cost = CalculateCost(0, uid);
        if (cost > 0)
        {
            var consumeEv = new TryConsumeFactionWorkshopPowerEvent("Clockwork", cost);
            RaiseLocalEvent(ref consumeEv);
            if (!consumeEv.Success)
                return;
        }

        if (!_net.IsServer)
        {
            args.Handled = true;
            return;
        }

        var spellItem = Spawn(MidasSpellPrototype, _transform.GetMoverCoordinates(uid));
        _hands.PickupOrDrop(uid, spellItem);

        _audio.PlayPvs(MidasCastSound, uid);
        _popup.PopupEntity(Loc.GetString("clockwork-midas-prepared"), uid, uid);

        args.Handled = true;
    }

    private void OnMidasDropped(EntityUid uid, SunriseTouchSpellMidasComponent comp, DroppedEvent args)
    {
        QueueDel(uid);
    }

    private void OnMidasAfterInteract(EntityUid uid, SunriseTouchSpellMidasComponent comp, AfterInteractEvent args)
    {
        if (args.Handled || args.Target == null)
            return;

        var target = args.Target.Value;
        if (target == args.User || Deleted(target))
            return;

        if (TryApplyMidasTouch(uid, target, args.User))
        {
            args.Handled = true;
        }
    }

    public bool TryApplyMidasTouch(EntityUid midasAura, EntityUid target, EntityUid user)
    {
        if (!_net.IsServer)
            return true;

        if (_cultistQuery.HasComponent(target)
            || _clockworkStructureQuery.HasComponent(target))
        {
            _popup.PopupEntity(Loc.GetString("clockwork-midas-fail-clockwork"), target, user);
            return false;
        }

        if (HasComp<BorgChassisComponent>(target) || HasComp<StationAiCoreComponent>(target))
        {
            var convertEv = new ConvertSiliconToClockworkEvent(target, user);
            RaiseLocalEvent(convertEv);

            _audio.PlayPvs(MidasCastSound, target);
            _popup.PopupCoordinates(Loc.GetString("clockwork-midas-silicon-converted", ("target", target)), _transform.GetMoverCoordinates(target), PopupType.Medium);
            QueueDel(midasAura);
            return true;
        }

        if (TryComp<StackComponent>(target, out var stack))
        {
            var stackType = stack.StackTypeId;
            var targetCoords = _transform.GetMoverCoordinates(target);

            // Metal to Brass (2 metal -> 1 brass)
            if (stackType == "Steel")
            {
                var available = stack.Count;
                if (available < 2)
                {
                    _popup.PopupEntity(Loc.GetString("clockwork-midas-not-enough-metal"), target, user);
                    return false;
                }

                var brassCount = available / 2;
                var metalConsumed = brassCount * 2;
                _stack.TryUse((target, stack), metalConsumed);

                var spawned = Spawn(SheetBrassPrototype, targetCoords);
                if (TryComp<StackComponent>(spawned, out var brassStack))
                    _stack.SetCount((spawned, brassStack), brassCount);

                _hands.PickupOrDrop(user, spawned);
                _audio.PlayPvs(MidasCastSound, targetCoords);
                _popup.PopupCoordinates(Loc.GetString("clockwork-midas-success-metal"), targetCoords, PopupType.Medium);
                QueueDel(midasAura);
                return true;
            }

            // Plasteel to Brass (1 plasteel -> 1 brass)
            if (stackType == "Plasteel")
            {
                var available = stack.Count;
                _stack.TryUse((target, stack), available);

                var spawned = Spawn(SheetBrassPrototype, targetCoords);
                if (TryComp<StackComponent>(spawned, out var brassStack))
                    _stack.SetCount((spawned, brassStack), available);

                _hands.PickupOrDrop(user, spawned);
                _audio.PlayPvs(MidasCastSound, targetCoords);
                _popup.PopupCoordinates(Loc.GetString("clockwork-midas-success-plasteel"), targetCoords, PopupType.Medium);
                QueueDel(midasAura);
                return true;
            }

            // Brass sheet -> choose Clock Slab or Integration Cog (consumes 1 brass)
            if (stackType == "Brass")
            {
                if (stack.Count < 1)
                    return false;

                _stack.TryUse((target, stack), 1);

                var entries = new List<RadialSelectorEntry>
                {
                    new("slab", Loc.GetString("ent-SunriseClockworkSlab"), PrototypeId: ClockSlabPrototype),
                    new("cog", Loc.GetString("ent-SunriseIntegrationCog"), PrototypeId: IntegrationCogPrototype),
                };

                _ui.OpenUi(midasAura, ClockworkMagicUiKey.MidasChoice, user);
                _ui.SetUiState(midasAura, ClockworkMagicUiKey.MidasChoice, new RadialSelectorBuiState(entries));
                return true;
            }
        }

        _popup.PopupEntity(Loc.GetString("clockwork-midas-fail-target"), target, user);
        return false;
    }
}
