using Content.Shared.Interaction.Events;
using Content.Shared.Verbs;
using Content.Shared.Whitelist;
using Robust.Shared.Network;

namespace Content.Shared._Sunrise.RadialSelector;

/// <summary>
/// Универсальная система радиальных меню инструментов, ритуалов и способностей.
/// </summary>
public sealed partial class RadialSelectorSystem : EntitySystem
{
    [Dependency] private INetManager _net = default!;
    [Dependency] private SharedUserInterfaceSystem _ui = default!;
    [Dependency] private EntityWhitelistSystem _whitelist = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<RadialSelectorComponent, UseInHandEvent>(OnUseInHand);
        SubscribeLocalEvent<RadialSelectorComponent, GetVerbsEvent<ActivationVerb>>(OnGetVerbs);
        SubscribeLocalEvent<BoundUIClosedEvent>(OnUiClosed);
    }

    private void OnUiClosed(BoundUIClosedEvent args)
    {
        if (_net.IsClient || !_ui.TryGetUiState<RadialSelectorBuiState>(args.Entity, args.UiKey, out var state))
            return;
        var entries = new Dictionary<NetEntity, List<RadialSelectorEntry>>(state.PersonalEntries);
        if (entries.Remove(GetNetEntity(args.Actor)))
            _ui.SetUiState(args.Entity, args.UiKey, new RadialSelectorBuiState(state.Entries, entries));
    }

    private void OnUseInHand(Entity<RadialSelectorComponent> ent, ref UseInHandEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = TryOpen(ent.AsNullable(), args.User);
    }

    private void OnGetVerbs(Entity<RadialSelectorComponent> ent, ref GetVerbsEvent<ActivationVerb> args)
    {
        if (!args.CanAccess || !args.CanInteract)
            return;

        if (ent.Comp.VerbText == null)
            return;

        if (!CanOpen(ent.AsNullable(), args.User, quiet: true))
            return;

        var user = args.User;
        args.Verbs.Add(new ActivationVerb
        {
            Text = Loc.GetString(ent.Comp.VerbText.Value),
            Act = () => TryOpen(ent.AsNullable(), user),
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

    public bool TryOpen(Entity<RadialSelectorComponent?> ent, EntityUid user)
    {
        if (!CanOpen(ent, user))
            return false;

        return _ui.TryOpenUi(ent.Owner, RadialSelectorUiKey.Key, user);
    }

    public bool CanOpen(Entity<RadialSelectorComponent?> ent, EntityUid user, bool quiet = false)
    {
        if (!Resolve(ent, ref ent.Comp, false) || TerminatingOrDeleted(ent))
            return false;

        if (ent.Comp.Whitelist != null && !_whitelist.IsValid(ent.Comp.Whitelist, user))
            return false;

        return true;
    }
}
