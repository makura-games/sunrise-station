using Content.Shared._Sunrise.RadialSelector;
using Content.Shared.Interaction.Events;
using Content.Shared.Verbs;
using Content.Shared.Whitelist;
using Robust.Shared.Player;

namespace Content.Shared._Sunrise.RadialSelector;

/// <summary>
/// Universal system managing radial selection menus for tools, rituals, and abilities.
/// </summary>
public sealed partial class RadialSelectorSystem : EntitySystem
{
    [Dependency] private SharedUserInterfaceSystem _ui = default!;
    [Dependency] private EntityWhitelistSystem _whitelist = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<RadialSelectorComponent, UseInHandEvent>(OnUseInHand);
        SubscribeLocalEvent<RadialSelectorComponent, GetVerbsEvent<ActivationVerb>>(OnGetVerbs);
    }

    private void OnUseInHand(Entity<RadialSelectorComponent> ent, ref UseInHandEvent args)
    {
        if (args.Handled)
            return;

        if (!CanOpen(ent, args.User))
            return;

        _ui.OpenUi(ent.Owner, RadialSelectorUiKey.Key, args.User);
        args.Handled = true;
    }

    private void OnGetVerbs(Entity<RadialSelectorComponent> ent, ref GetVerbsEvent<ActivationVerb> args)
    {
        if (!args.CanAccess || !args.CanInteract)
            return;

        if (ent.Comp.VerbText == null)
            return;

        if (!CanOpen(ent, args.User))
            return;

        var user = args.User;
        args.Verbs.Add(new ActivationVerb
        {
            Text = Loc.GetString(ent.Comp.VerbText.Value),
            Act = () =>
            {
                _ui.OpenUi(ent.Owner, RadialSelectorUiKey.Key, user);
            },
        });
    }

    public bool CanOpen(Entity<RadialSelectorComponent> ent, EntityUid user)
    {
        if (ent.Comp.Whitelist != null && !_whitelist.IsValid(ent.Comp.Whitelist, user))
            return false;

        return true;
    }
}
