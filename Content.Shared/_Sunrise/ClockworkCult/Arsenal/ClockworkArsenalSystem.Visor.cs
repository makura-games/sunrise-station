using Content.Shared._Sunrise.ClockworkCult.Arsenal.Components;
using Content.Shared.Actions;
using Content.Shared.Flash;
using Content.Shared.Flash.Components;
using Content.Shared.Interaction;
using Content.Shared.Interaction.Events;
using Content.Shared.Popups;
using Content.Shared.Toggleable;

namespace Content.Shared._Sunrise.ClockworkCult.Arsenal;

public sealed partial class ClockworkArsenalSystem
{
    private void InitializeVisor()
    {
        SubscribeLocalEvent<ClockworkJudicialVisorComponent, GetItemActionsEvent>(OnVisorGetActions);
        SubscribeLocalEvent<ClockworkJudicialVisorComponent, ClockworkToggleVisorActionEvent>(OnVisorToggleAction);
        SubscribeLocalEvent<ClockworkJudicialVisorComponent, UseInHandEvent>(OnVisorUseInHand);
    }

    private void OnVisorGetActions(Entity<ClockworkJudicialVisorComponent> ent, ref GetItemActionsEvent args)
    {
        args.AddAction(ref ent.Comp.ToggleActionEntity, ent.Comp.ToggleAction);
    }

    private void OnVisorToggleAction(Entity<ClockworkJudicialVisorComponent> ent, ref ClockworkToggleVisorActionEvent args)
    {
        if (args.Handled)
            return;

        if (TryToggleVisor(ent, args.Performer))
            args.Handled = true;
    }

    private void OnVisorUseInHand(Entity<ClockworkJudicialVisorComponent> ent, ref UseInHandEvent args)
    {
        if (args.Handled)
            return;

        if (TryToggleVisor(ent, args.User))
            args.Handled = true;
    }

    public bool CanToggleVisor(Entity<ClockworkJudicialVisorComponent> ent, EntityUid user, bool quiet = false)
    {
        if (!_cultistQuery.HasComponent(user))
            return false;

        return true;
    }

    public bool TryToggleVisor(Entity<ClockworkJudicialVisorComponent> ent, EntityUid user)
    {
        if (!CanToggleVisor(ent, user))
            return false;

        ToggleVisor(ent, user);
        return true;
    }

    private void ToggleVisor(Entity<ClockworkJudicialVisorComponent> ent, EntityUid user)
    {
        ent.Comp.IsActive = !ent.Comp.IsActive;

        if (ent.Comp.IsActive)
        {
            RemComp<FlashImmunityComponent>(ent.Owner);
            _pointLight.SetEnabled(ent.Owner, true);
            _clothing.SetEquippedPrefix(ent.Owner, "judicial_visor_1");
            _appearance.SetData(ent.Owner, ToggleableVisuals.Enabled, true);

            _audio.PlayPredicted(VisorOnSound, ent.Owner, user);
            _popup.PopupEntity(Loc.GetString("clockwork-visor-toggled-on"), user, user);
        }
        else
        {
            EnsureComp<FlashImmunityComponent>(ent.Owner);
            _pointLight.SetEnabled(ent.Owner, false);
            _clothing.SetEquippedPrefix(ent.Owner, "judicial_visor_0");
            _appearance.SetData(ent.Owner, ToggleableVisuals.Enabled, false);

            _audio.PlayPredicted(VisorOffSound, ent.Owner, user);
            _popup.PopupEntity(Loc.GetString("clockwork-visor-toggled-off"), user, user);
        }

        Dirty(ent);
    }
}
