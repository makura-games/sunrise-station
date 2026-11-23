using Content.Shared._Sunrise.ClockworkCult.Arsenal.Components;
using Content.Shared.Actions;
using Content.Shared.Flash.Components;
using Content.Shared.Interaction.Events;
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

    /// <summary>
    /// Validates whether a user can switch modes on the judicial visor.
    /// </summary>
    public bool CanToggleVisor(Entity<ClockworkJudicialVisorComponent> ent, EntityUid user, bool quiet = false)
    {
        return _cultistQuery.HasComponent(user);
    }

    /// <summary>
    /// Switches the judicial visor between flash protection and night vision modes.
    /// </summary>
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
        Dirty(ent);

        if (ent.Comp.IsActive)
        {
            RemComp<FlashImmunityComponent>(ent.Owner);
            _nightVision.SetEnabled(ent.Owner, true, viewer: user);
            _clothing.SetEquippedPrefix(ent.Owner, "on");
            _appearance.SetData(ent.Owner, ToggleableVisuals.Enabled, true);

            _audio.PlayPredicted(VisorOnSound, ent.Owner, user);
            _popup.PopupClient(Loc.GetString("clockwork-visor-toggled-on"), user, user);
        }
        else
        {
            EnsureComp<FlashImmunityComponent>(ent.Owner);
            _nightVision.SetEnabled(ent.Owner, false, viewer: user);
            _clothing.SetEquippedPrefix(ent.Owner, null);
            _appearance.SetData(ent.Owner, ToggleableVisuals.Enabled, false);

            _audio.PlayPredicted(VisorOffSound, ent.Owner, user);
            _popup.PopupClient(Loc.GetString("clockwork-visor-toggled-off"), user, user);
        }
    }
}
