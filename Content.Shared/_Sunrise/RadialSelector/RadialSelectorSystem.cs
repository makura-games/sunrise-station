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

    /// <summary>
    /// Обновляет записи одного пользователя, сохраняя меню остальных пользователей.
    /// Данные передаются общим состоянием BUI и не предназначены для секретной информации.
    /// </summary>
    public void SetPersonalEntries(EntityUid owner, EntityUid actor, List<RadialSelectorEntry> entries, Enum? key = null)
    {
        key ??= RadialSelectorUiKey.Key;
        _ui.TryGetUiState<RadialSelectorBuiState>(owner, key, out var state);
        var personalEntries = state == null
            ? new Dictionary<NetEntity, List<RadialSelectorEntry>>()
            : new Dictionary<NetEntity, List<RadialSelectorEntry>>(state.PersonalEntries);
        personalEntries[GetNetEntity(actor)] = new List<RadialSelectorEntry>(entries);
        _ui.SetUiState(owner, key,
            new RadialSelectorBuiState(state?.Entries ?? new List<RadialSelectorEntry>(), personalEntries));
    }

    public bool CanOpen(Entity<RadialSelectorComponent> ent, EntityUid user)
    {
        if (ent.Comp.Whitelist != null && !_whitelist.IsValid(ent.Comp.Whitelist, user))
            return false;

        return true;
    }
}
