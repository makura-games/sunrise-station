using Content.Shared._Sunrise.ClockworkCult.Arsenal.Components;
using Content.Shared.Flash.Components;
using Content.Shared.Item.ItemToggle.Components;

namespace Content.Shared._Sunrise.ClockworkCult.Arsenal;

public sealed partial class ClockworkArsenalSystem
{
    private void InitializeVisor()
    {
        SubscribeLocalEvent<ClockworkJudicialVisorComponent, ItemToggleActivateAttemptEvent>(OnVisorActivateAttempt);
        SubscribeLocalEvent<ClockworkJudicialVisorComponent, ItemToggledEvent>(OnVisorToggled);
    }

    private void OnVisorActivateAttempt(Entity<ClockworkJudicialVisorComponent> ent, ref ItemToggleActivateAttemptEvent args)
    {
        if (args.User is not { } user || !_cultistQuery.HasComponent(user))
        {
            args.Cancelled = true;
            args.Silent = true;
        }
    }

    private void OnVisorToggled(Entity<ClockworkJudicialVisorComponent> ent, ref ItemToggledEvent args)
    {
        if (args.Activated)
            RemComp<FlashImmunityComponent>(ent);
        else
            EnsureComp<FlashImmunityComponent>(ent);
    }
}
