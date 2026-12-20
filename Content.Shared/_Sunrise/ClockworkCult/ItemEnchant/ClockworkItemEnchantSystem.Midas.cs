using Content.Shared._Sunrise.ItemEnchant;
using Content.Shared._Sunrise.ClockworkCult;
using Content.Shared._Sunrise.ClockworkCult.Components;
using Content.Shared._Sunrise.FactionWorkshop;
using Content.Shared._Sunrise.Hands;
using Content.Shared._Sunrise.RadialSelector;
using Content.Shared.DoAfter;
using Content.Shared.Hands.Components;
using Content.Shared.IdentityManagement;
using Content.Shared.Interaction;
using Content.Shared.Interaction.Events;
using Content.Shared.Popups;
using Content.Shared.Silicons.Borgs.Components;
using Content.Shared.Silicons.StationAi;
using Content.Shared.Sound;
using Content.Shared.Stacks;
using Robust.Shared.Audio;
using Robust.Shared.Prototypes;

namespace Content.Shared._Sunrise.ClockworkCult.ItemEnchant;

/// <summary>
/// Модуль касания Мидаса: подготовка действия, аура в руке
/// и превращение металлов и силиконов.
/// </summary>
public sealed partial class ClockworkItemEnchantSystem
{
    [Dependency] private SharedStationAiSystem _stationAi = default!;
    [Dependency] private HandSpellSystem _handSpell = default!;


    private void InitializeMidas()
    {
        SubscribeLocalEvent<ClockworkCultistComponent, ClockworkMidasTouchActionEvent>(OnMidasAction);
        SubscribeLocalEvent<SunriseTouchSpellMidasComponent, AfterInteractEvent>(OnMidasAfterInteract);
        SubscribeLocalEvent<SunriseTouchSpellMidasComponent, ComponentShutdown>(OnMidasShutdown);
        SubscribeLocalEvent<SunriseTouchSpellMidasComponent, UseInHandEvent>(OnMidasUseInHand, before: new[] { typeof(SharedEmitSoundSystem) });
        SubscribeLocalEvent<SunriseTouchSpellMidasComponent, RadialSelectorSelectedMessage>(OnMidasRadialSelected);
        SubscribeLocalEvent<SunriseTouchSpellMidasComponent, ClockworkMidasSiliconDoAfterEvent>(OnMidasSiliconDoAfter);
    }

    private void OnMidasAction(Entity<ClockworkCultistComponent> ent, ref ClockworkMidasTouchActionEvent args)
    {
        if (args.Handled)
            return;

        if (TryToggleMidasAura((ent.Owner, ent.Comp), args.Action.Owner))
            args.Handled = true;
    }

    private void OnMidasUseInHand(Entity<SunriseTouchSpellMidasComponent> ent, ref UseInHandEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = TryDispelMidasAura(ent.AsNullable(), args.User);
    }

    /// <summary>
    /// Проверяет, что пользователь удерживает действующую ауру.
    /// </summary>
    public bool CanDispelMidasAura(Entity<SunriseTouchSpellMidasComponent?> ent, EntityUid user, bool quiet = false)
    {
        return Resolve(ent, ref ent.Comp, false)
            && _handSpell.IsActive(ent.Owner)
            && !TerminatingOrDeleted(ent.Owner)
            && !EntityManager.IsQueuedForDeletion(ent.Owner)
            && _hands.IsHolding(user, ent.Owner);
    }

    /// <summary>
    /// Развеивает ауру из руки пользователя.
    /// </summary>
    public bool TryDispelMidasAura(Entity<SunriseTouchSpellMidasComponent?> ent, EntityUid user)
    {
        if (!CanDispelMidasAura(ent, user))
            return false;

        if (_net.IsServer)
        {
            _handSpell.TryDispel(ent.Owner);
            _popup.PopupEntity(Loc.GetString("clockwork-midas-dispelled"), user, user);
        }

        return true;
    }

    private void OnMidasRadialSelected(Entity<SunriseTouchSpellMidasComponent> ent, ref RadialSelectorSelectedMessage args)
    {
        if (!Equals(args.UiKey, ClockworkMagicUiKey.MidasChoice))
            return;

        _ui.CloseUi(ent.Owner, ClockworkMagicUiKey.MidasChoice, args.Actor);

        if (!_net.IsServer)
            return;

        var selectedProto = args.SelectedId switch
        {
            "slab" => ent.Comp.ClockSlabPrototype,
            "cog" => ent.Comp.IntegrationCogPrototype,
            _ => (EntProtoId?)null,
        };

        var brassTarget = ent.Comp.PendingBrassTarget;
        ent.Comp.PendingBrassTarget = null;

        if (selectedProto == null || brassTarget == null || Deleted(brassTarget.Value))
            return;

        if (!CanApplyMidasTouch(ent.AsNullable(), brassTarget.Value, args.Actor, quiet: true))
            return;

        var targetCoords = _transform.GetMoverCoordinates(brassTarget.Value);

        if (!TryComp<StackComponent>(brassTarget.Value, out var brassStack)
            || brassStack.StackTypeId != ent.Comp.BrassStackType
            || !_stack.TryUse((brassTarget.Value, brassStack), 1))
        {
            return;
        }

        var castSound = ent.Comp.CastSound ?? Comp<ClockworkCultistComponent>(args.Actor).MidasCastSound;
        var spawned = Spawn(selectedProto.Value, targetCoords);
        CompleteMidasCast(ent, args.Actor);
        _hands.TryPickupAnyHand(args.Actor, spawned);
        _audio.PlayPvs(castSound, targetCoords);
        _popup.PopupEntity(Loc.GetString("clockwork-midas-brass-crafted", ("item", spawned)), args.Actor, args.Actor);
    }

    private void OnMidasDoAfter(EntityUid uid, ClockworkCultistComponent comp, ClockworkMidasDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled || !CanUseMidasTouch(uid))
            return;

        if (HasPreparedMidasAction(uid))
        {
            if (_net.IsServer)
                _popup.PopupEntity(Loc.GetString("clockwork-midas-already-prepared"), uid, uid);
            args.Handled = true;
            return;
        }

        if (!_net.IsServer)
        {
            args.Handled = true;
            return;
        }

        SendInstantPreparationStart(args, Loc.GetString("clockwork-midas-channeling"));

        var cost = CalculateCost(0, uid);
        if (cost > 0)
        {
            var consumeEv = new TryConsumeFactionWorkshopPowerEvent(comp.MidasFaction, cost);
            RaiseLocalEvent(ref consumeEv);
            if (!consumeEv.Success)
                return;
        }

        // Выдаём подготовленный одноразовый экшен (как в clock_magic.dm:194-200).
        if (!_actions.AddAction(uid, ref comp.MidasAction, comp.MidasActionPrototype))
            return;
        Dirty(uid, comp);

        SendPreparationMessage(uid, Loc.GetString("clockwork-midas-prepared"));
        args.Handled = true;
    }

    private void OnMidasShutdown(Entity<SunriseTouchSpellMidasComponent> ent, ref ComponentShutdown args)
    {
        ent.Comp.PendingBrassTarget = null;
        if (_net.IsServer && TryComp<HandSpellComponent>(ent.Owner, out var spell) &&
            spell.InitialHolder is { } holder)
            _ui.CloseUi(ent.Owner, ClockworkMagicUiKey.MidasChoice, holder);
    }

    private void OnMidasAfterInteract(EntityUid uid, SunriseTouchSpellMidasComponent comp, AfterInteractEvent args)
    {
        if (args.Handled || args.Target == null || !args.CanReach)
            return;

        if (TryApplyMidasTouch((uid, comp), args.Target.Value, args.User))
            args.Handled = true;
    }

    private bool CanUseMidasTouch(EntityUid user)
    {
        return HasComp<HandsComponent>(user)
            && !_borgQuery.HasComponent(user)
            && !_scarabQuery.HasComponent(user)
            && !HasComp<StationAiHeldComponent>(user)
            && !_aiCoreQuery.HasComponent(user);
    }

    /// <summary>
    /// Проверяет возможность развеять ауру или призвать её в пустую руку.
    /// </summary>
    public bool CanToggleMidasAura(Entity<ClockworkCultistComponent?> ent, bool quiet = false)
    {
        if (!_cultistQuery.Resolve(ent, ref ent.Comp, false))
            return false;

        if (!CanUseMidasTouch(ent.Owner))
            return false;

        return _handSpell.CanToggleHandSpell(ent.Owner, ent.Comp.MidasSpellPrototype,
            noFreeHandPopup: "clockwork-midas-no-empty-hand", quiet: quiet);
    }

    /// <summary>
    /// Переключает ауру в руке, привязывая новую к действию <paramref name="sourceAction"/>.
    /// </summary>
    public bool TryToggleMidasAura(Entity<ClockworkCultistComponent?> ent, EntityUid? sourceAction = null)
    {
        if (!_cultistQuery.Resolve(ent, ref ent.Comp, false))
            return false;

        if (!CanToggleMidasAura((ent.Owner, ent.Comp)))
            return false;

        return ToggleMidasAura((ent.Owner, ent.Comp), sourceAction);
    }

    /// <summary>
    /// Начинает подготовку одноразового действия касания Мидаса.
    /// </summary>
    public void StartMidasChanneling(EntityUid user)
    {
        if (!CanUseMidasTouch(user))
        {
            _popup.PopupEntity(Loc.GetString("clockwork-magic-no-items"), user, user);
            return;
        }

        if (HasPreparedMidasAction(user))
        {
            _popup.PopupEntity(Loc.GetString("clockwork-midas-already-prepared"), user, user);
            return;
        }

        var cost = CalculateCost(0, user);
        if (cost > 0)
        {
            var powerEv = new GetFactionWorkshopPowerEvent(Comp<ClockworkCultistComponent>(user).MidasFaction);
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

        var delay = GetCastDelay(Comp<ClockworkCultistComponent>(user).MidasCastDelay, user);

        var ev = new ClockworkMidasDoAfterEvent();
        var doAfterArgs = new DoAfterArgs(EntityManager, user, delay, ev, user)
        {
            BreakOnMove = true,
            BreakOnDamage = true,
            NeedHand = true,
        };

        StartPreparation(doAfterArgs, Loc.GetString("clockwork-midas-channeling"));
    }

    /// <summary>
    /// Проверяет возможность касания цели без изменения состояния.
    /// </summary>
    public bool CanApplyMidasTouch(
        Entity<SunriseTouchSpellMidasComponent?> midasAura,
        EntityUid target,
        EntityUid user,
        bool quiet = false)
    {
        if (!Resolve(midasAura, ref midasAura.Comp, false)
            || !_handSpell.IsActive(midasAura.Owner)
            || Deleted(midasAura.Owner)
            || !_cultistQuery.HasComponent(user)
            || !CanUseMidasTouch(user))
            return false;

        if (target == user || TerminatingOrDeleted(target) || EntityManager.IsQueuedForDeletion(target)
            || EntityManager.IsQueuedForDeletion(midasAura.Owner)
            || !_hands.IsHolding(user, midasAura.Owner)
            || !_interaction.InRangeUnobstructed(user, target))
            return false;

        var comp = midasAura.Comp;

        if (_aiCoreQuery.TryGetComponent(target, out var aiCore))
        {
            if (_stationAi.TryGetHeld((target, aiCore), out var brainUid)
                && !Deleted(brainUid.Value)
                && !_mobState.IsDead(brainUid.Value)
                && _cultistQuery.HasComponent(brainUid.Value))
            {
                if (!quiet)
                    _popup.PopupEntity(Loc.GetString("clockwork-midas-ai-already-converted"), target, user);
                return false;
            }

            return true;
        }

        if (_cultistQuery.HasComponent(target) || _clockworkStructureQuery.HasComponent(target) || _scarabQuery.HasComponent(target))
        {
            if (!quiet)
                _popup.PopupEntity(Loc.GetString("clockwork-midas-fail-clockwork"), target, user);
            return false;
        }

        if (_borgQuery.HasComponent(target))
        {
            if (_mobState.IsDead(target))
            {
                if (!quiet)
                    _popup.PopupEntity(Loc.GetString("clockwork-midas-silicon-dead"), target, user);
                return false;
            }

            return true;
        }

        if (TryComp<StackComponent>(target, out var stack))
        {
            var stackType = stack.StackTypeId;

            if (stackType == comp.MetalStackType && comp.MetalToBrassRatio > 0)
            {
                if (stack.Count < comp.MetalToBrassRatio)
                {
                    if (!quiet)
                    {
                        _popup.PopupEntity(
                            Loc.GetString("clockwork-midas-not-enough-metal", ("required", comp.MetalToBrassRatio)),
                            target,
                            user);
                    }
                    return false;
                }

                return true;
            }

            // Два стержня эквивалентны одной стали, курс стали в латунь — 5:1.
            if (stackType == "MetalRod")
            {
                var rodsPerBrass = comp.MetalToBrassRatio * 2;
                if (stack.Count < rodsPerBrass)
                {
                    if (!quiet)
                    {
                        _popup.PopupEntity(
                            Loc.GetString("clockwork-midas-not-enough-metal", ("required", rodsPerBrass)),
                            target,
                            user);
                    }
                    return false;
                }

                return true;
            }

            if (stackType == comp.PlasteelStackType)
                return stack.Count > 0;

            if (stackType == comp.BrassStackType)
                return stack.Count >= 1;
        }

        if (!quiet)
            _popup.PopupEntity(Loc.GetString("clockwork-midas-fail-target"), target, user);
        return false;
    }

    /// <summary>
    /// Пытается превратить металл или обратить силикона касанием Мидаса.
    /// </summary>
    public bool TryApplyMidasTouch(Entity<SunriseTouchSpellMidasComponent?> midasAura, EntityUid target, EntityUid user)
    {
        if (!Resolve(midasAura, ref midasAura.Comp, false))
            return false;

        if (!CanApplyMidasTouch((midasAura.Owner, midasAura.Comp), target, user))
            return false;

        if (!_net.IsServer)
            return true;

        return ApplyMidasTouch((midasAura.Owner, midasAura.Comp), target, user);
    }

    private bool ToggleMidasAura(Entity<ClockworkCultistComponent> ent, EntityUid? sourceAction)
    {
        var wasHeld = TryGetHeldMidasAura(ent.Owner, out _);
        if (!_handSpell.TryToggleHandSpell(ent.Owner, ent.Comp.MidasSpellPrototype,
                noFreeHandPopup: "clockwork-midas-no-empty-hand"))
            return false;

        if (!_net.IsServer)
            return true;

        if (!wasHeld && TryGetHeldMidasAura(ent.Owner, out var spellItem) &&
            TryComp<SunriseTouchSpellMidasComponent>(spellItem, out var midasComp))
            midasComp.SourceAction = sourceAction;

        _popup.PopupEntity(Loc.GetString(wasHeld ? "clockwork-midas-dispelled" : "clockwork-midas-invoked"),
            ent.Owner, ent.Owner);
        return true;
    }

    private bool ApplyMidasTouch(Entity<SunriseTouchSpellMidasComponent> midasAura, EntityUid target, EntityUid user)
    {
        var comp = midasAura.Comp;

        if (_aiCoreQuery.TryGetComponent(target, out var aiCore))
        {
            var hasBrain = _stationAi.TryGetHeld((target, aiCore), out var brainUid) && !Deleted(brainUid.Value);
            if (!hasBrain || _mobState.IsDead(brainUid!.Value))
            {
                // Пустое ядро или мёртвый ИИ мгновенно трансмутируются в скорлупу мародёра.
                var aiCoords = _transform.GetMoverCoordinates(target);
                Spawn(comp.MarauderShellPrototype, aiCoords);
                _audio.PlayPvs(comp.CastSound ?? Comp<ClockworkCultistComponent>(user).MidasCastSound, aiCoords);
                _popup.PopupEntity(Loc.GetString("clockwork-midas-ai-marauder"), user, user, PopupType.Medium);
                QueueDel(target);
                CompleteMidasCast(midasAura, user);
                return true;
            }

            return StartSiliconMidasDoAfter(midasAura, target, user, "clockwork-midas-ai-start");
        }

        if (_borgQuery.HasComponent(target))
        {
            return StartSiliconMidasDoAfter(midasAura, target, user, "clockwork-midas-borg-start");
        }

        if (!TryComp<StackComponent>(target, out var stack))
            return false;

        var stackType = stack.StackTypeId;
        var targetCoords = _transform.GetMoverCoordinates(target);

        // Конвертация стали в латунь (по умолчанию 5:1 — CLOCK_METAL_TO_BRASS).
        if (stackType == comp.MetalStackType && comp.MetalToBrassRatio > 0)
        {
            var brassCount = stack.Count / comp.MetalToBrassRatio;
            var metalConsumed = brassCount * comp.MetalToBrassRatio;
            if (!_stack.TryUse((target, stack), metalConsumed))
                return false;

            var castSound = comp.CastSound ?? Comp<ClockworkCultistComponent>(user).MidasCastSound;
            var spawned = Spawn(comp.SheetBrassPrototype, targetCoords);
            if (TryComp<StackComponent>(spawned, out var brassStack))
                _stack.SetCount((spawned, brassStack), brassCount);

            CompleteMidasCast(midasAura, user);
            _hands.TryPickupAnyHand(user, spawned);
            _audio.PlayPvs(castSound, targetCoords);
            _popup.PopupCoordinates(Loc.GetString("clockwork-midas-success-metal"), targetCoords, PopupType.Medium);
            return true;
        }

        // Два стержня эквивалентны одной стали, курс стали в латунь — 5:1.
        if (stackType == "MetalRod")
        {
            var rodsPerBrass = comp.MetalToBrassRatio * 2;
            var brassCount = stack.Count / rodsPerBrass;
            var rodsConsumed = brassCount * rodsPerBrass;
            if (!_stack.TryUse((target, stack), rodsConsumed))
                return false;

            var castSound = comp.CastSound ?? Comp<ClockworkCultistComponent>(user).MidasCastSound;
            var spawned = Spawn(comp.SheetBrassPrototype, targetCoords);
            if (TryComp<StackComponent>(spawned, out var brassStack))
                _stack.SetCount((spawned, brassStack), brassCount);

            CompleteMidasCast(midasAura, user);
            _hands.TryPickupAnyHand(user, spawned);
            _audio.PlayPvs(castSound, targetCoords);
            _popup.PopupCoordinates(Loc.GetString("clockwork-midas-success-metal"), targetCoords, PopupType.Medium);
            return true;
        }

        // Конвертация пластали в латунь (1:1).
        if (stackType == comp.PlasteelStackType)
        {
            var available = stack.Count;
            if (!_stack.TryUse((target, stack), available))
                return false;

            var castSound = comp.CastSound ?? Comp<ClockworkCultistComponent>(user).MidasCastSound;
            var spawned = Spawn(comp.SheetBrassPrototype, targetCoords);
            if (TryComp<StackComponent>(spawned, out var brassStack))
                _stack.SetCount((spawned, brassStack), available);

            CompleteMidasCast(midasAura, user);
            _hands.TryPickupAnyHand(user, spawned);
            _audio.PlayPvs(castSound, targetCoords);
            _popup.PopupCoordinates(Loc.GetString("clockwork-midas-success-plasteel"), targetCoords, PopupType.Medium);
            return true;
        }

        // Латунь -> выбор плиты или интеграционной шестерни (лист списывается только после подтверждения в UI).
        if (stackType == comp.BrassStackType)
        {
            comp.PendingBrassTarget = target;

            var entries = new List<RadialSelectorEntry>
            {
                new("slab", _proto.Index(comp.ClockSlabPrototype).Name, PrototypeId: comp.ClockSlabPrototype),
                new("cog", _proto.Index(comp.IntegrationCogPrototype).Name, PrototypeId: comp.IntegrationCogPrototype),
            };

            _ui.OpenUi(midasAura.Owner, ClockworkMagicUiKey.MidasChoice, user);
            _selector.SetPersonalEntries(midasAura.Owner, user, entries, ClockworkMagicUiKey.MidasChoice);
            return true;
        }

        return false;
    }

    private bool TryGetHeldMidasAura(EntityUid user, out EntityUid aura)
    {
        foreach (var held in _hands.EnumerateHeld(user))
        {
            if (HasComp<SunriseTouchSpellMidasComponent>(held))
            {
                aura = held;
                return true;
            }
        }

        aura = EntityUid.Invalid;
        return false;
    }

    private bool HasPreparedMidasAction(EntityUid user)
    {
        return _cultistQuery.TryComp(user, out var cultist)
            && cultist.MidasAction is { } action
            && !TerminatingOrDeleted(action)
            && !EntityManager.IsQueuedForDeletion(action)
            && _actions.GetAction(action, logError: false) is { } prepared
            && prepared.Comp.AttachedEntity == user;
    }

    private bool StartSiliconMidasDoAfter(
        Entity<SunriseTouchSpellMidasComponent> midasAura,
        EntityUid target,
        EntityUid user,
        string startPopupKey)
    {
        var comp = midasAura.Comp;
        var doAfterArgs = new DoAfterArgs(
            EntityManager,
            user,
            comp.SiliconConvertDelay,
            new ClockworkMidasSiliconDoAfterEvent(),
            midasAura.Owner,
            target: target,
            used: midasAura.Owner)
        {
            BreakOnMove = true,
            BreakOnDamage = true,
            NeedHand = true,
        };

        if (!_doAfter.TryStartDoAfter(doAfterArgs))
            return false;

        _popup.PopupEntity(
            Loc.GetString(startPopupKey, ("user", Identity.Entity(user, EntityManager)), ("target", Identity.Entity(target, EntityManager))),
            target,
            PopupType.MediumCaution);
        _audio.PlayPvs(comp.SiliconStartSound, target);
        Spawn(comp.SparksPrototype, _transform.GetMoverCoordinates(target));
        return true;
    }

    private void OnMidasSiliconDoAfter(Entity<SunriseTouchSpellMidasComponent> midasAura, ref ClockworkMidasSiliconDoAfterEvent args)
    {
        if (args.Cancelled
            || args.Handled
            || Deleted(midasAura.Owner)
            || !_cultistQuery.HasComponent(args.User)
            || args.Target is not { } target
            || Deleted(target))
        {
            return;
        }

        if (!_net.IsServer)
        {
            args.Handled = true;
            return;
        }

        if (!CanApplyMidasTouch((midasAura.Owner, midasAura.Comp), target, args.User, quiet: true))
            return;

        if (_aiCoreQuery.TryGetComponent(target, out var aiCore))
        {
            var hasBrain = _stationAi.TryGetHeld((target, aiCore), out var brainUid) && !Deleted(brainUid.Value);
            if (!hasBrain || _mobState.IsDead(brainUid!.Value))
                return;
        }

        var convertEv = new ConvertSiliconToClockworkEvent(target, args.User, stunBorg: true, stunDuration: midasAura.Comp.BorgStunDuration);
        RaiseLocalEvent(convertEv);
        if (!convertEv.Success)
            return;

        _audio.PlayPvs(midasAura.Comp.CastSound ?? Comp<ClockworkCultistComponent>(args.User).MidasCastSound, target);
        _popup.PopupCoordinates(Loc.GetString("clockwork-midas-silicon-converted", ("target", target)), _transform.GetMoverCoordinates(target), PopupType.Medium);
        CompleteMidasCast(midasAura, args.User);
        args.Handled = true;
    }

    private void CompleteMidasCast(Entity<SunriseTouchSpellMidasComponent> ent, EntityUid user)
    {
        if (ent.Comp.SourceAction is { } actionEnt && !Deleted(actionEnt))
        {
            _actions.RemoveAction(user, actionEnt);
            QueueDel(actionEnt);
        }

        if (_cultistQuery.TryComp(user, out var cultist) && cultist.MidasAction == ent.Comp.SourceAction)
        {
            cultist.MidasAction = null;
            Dirty(user, cultist);
        }

        var whisperPhrase = Loc.GetString(ent.Comp.CastWhisperPhrase);
        if (!string.IsNullOrWhiteSpace(whisperPhrase))
        {
            var whisperEv = new ClockworkMidasAppliedEvent(user, whisperPhrase);
            RaiseLocalEvent(ref whisperEv);
        }

        if (!_handSpell.TryDispel(ent.Owner))
            QueueDel(ent.Owner);
    }
}
