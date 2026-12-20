using Content.Shared.Clothing.EntitySystems;
using Content.Shared.Clothing.Components;
using Content.Shared.Clothing;
using Content.Shared._Sunrise.Antags.Abductor;
using System;
using Content.Shared.ActionBlocker;
using Content.Shared.Interaction;
using Content.Shared.Item.ItemToggle.Components;
using Content.Shared.Trigger.Systems;
using Robust.Shared.Utility;

namespace Content.Server._Sunrise.Antags.Abductor;

public sealed partial class AbductorSystem
{
    [Dependency] private ClothingSystem _clothing = default!;
    [Dependency] private TriggerSystem _vestTrigger = default!;
    public void InitializeVest()
    {
        InitializeVestProjection();
        SubscribeLocalEvent<AbductorVestComponent, AfterInteractEvent>(OnVestInteract);
        SubscribeLocalEvent<AbductorVestComponent, ItemSwitchedEvent>(OnItemSwitch);
        SubscribeLocalEvent<AbductorVestComponent, ClothingGotEquippedEvent>(OnVestEquippedForArmorAction);
        SubscribeLocalEvent<AbductorVestComponent, AbductorVestActionEvent>(OnVestAction);
    }

    private void OnVestEquippedForArmorAction(Entity<AbductorVestComponent> ent, ref ClothingGotEquippedEvent args)
    {
        UpdateAgentScientistArmorAction(args.Wearer);
        if (HasComp<AbductorAgentComponent>(args.Wearer))
            _actions.AddAction(args.Wearer, ref ent.Comp.SelectAppearanceAction, _selectAppearance);
    }

    private void OnVestAction(Entity<AbductorVestComponent> ent, ref AbductorVestActionEvent args)
    {
        if (!args.Handled && TryUseVestAction(ent, args.Performer))
            args.Handled = true;
    }

    /// <summary>
    /// Применяет функцию надетого жилета в соответствии с его режимом.
    /// </summary>
    public bool TryUseVestAction(Entity<AbductorVestComponent> ent, EntityUid user)
    {
        if (!_inv.TryGetSlotEntity(user, "outerClothing", out var armor) || armor != ent.Owner
            || !HasComp<AbductorAgentComponent>(user))
            return false;

        return ent.Comp.CurrentState == AbductorArmorModeType.Combat
            ? _vestTrigger.Trigger(ent.Owner, user, predicted: false)
            : _actionBlockerSystem.CanInteract(user, ent.Owner) && TryToggleVestProjection(ent, user);
    }
    private void OnItemSwitch(EntityUid uid, AbductorVestComponent component, ref ItemSwitchedEvent args)
    {

        if (!Enum.TryParse<AbductorArmorModeType>(args.State, ignoreCase: true, out var state))
            return;

        component.CurrentState = state;
        Dirty(uid, component);

        if (TryComp<ToggleClothingComponent>(uid, out var toggle) && toggle.ActionEntity is { } action)
        {
            var combat = component.CurrentState == AbductorArmorModeType.Combat;
            _actions.SetUseDelay(action, TimeSpan.FromSeconds(combat ? 30 : 5));
            _actions.SetIcon(action, new SpriteSpecifier.Rsi(
                new ResPath("/Textures/_Sunrise/Abductor/Clothing/OuterClothing/Armor/abductor.rsi"),
                combat ? "combat-icon" : "icon"));
        }

        var user = Transform(uid).ParentUid;
        UpdateAgentScientistArmorAction(user);

        if (state == AbductorArmorModeType.Combat)
        {
            RemoveVestProjection(user, false);
            if (TryComp<ClothingComponent>(uid, out var clothingComponent))
                _clothing.SetEquippedPrefix(uid, "combat", clothingComponent);

        }
        else if (TryComp<ClothingComponent>(uid, out var clothing))
        {
            _clothing.SetEquippedPrefix(uid, "stealth", clothing);
        }
    }

    private void OnVestInteract(Entity<AbductorVestComponent> ent, ref AfterInteractEvent args)
    {
        if (!_actionBlockerSystem.CanInstrumentInteract(args.User, args.Used, args.Target)) return;
        if (!args.Target.HasValue) return;

        if (TryComp<AbductorConsoleComponent>(args.Target, out var console))
        {
            var netEntity = GetNetEntity(ent);
            console.Armor = netEntity;
            _popup.PopupEntity(Loc.GetString("abductors-ui-vest-linked"), args.User);
            UpdateGui(netEntity, (args.Target.Value, console));
        }
    }
}
