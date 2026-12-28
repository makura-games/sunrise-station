using Content.Shared._Sunrise.InteractionsPanel.Data.Components;
using Content.Shared._Sunrise.InteractionsPanel.Data.UI;
using Content.Shared.Mobs.Systems;
using Content.Shared.Verbs;
using Robust.Shared.Network;
using Robust.Shared.Utility;

namespace Content.Shared._Sunrise.InteractionsPanel;

/// <summary>
/// Общая система панели взаимодействий для мгновенного отображения кнопки в контекстном меню.
/// </summary>
public sealed partial class SharedInteractionsPanelSystem : EntitySystem
{
    [Dependency] private INetManager _net = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private SharedUserInterfaceSystem _ui = default!;


    [SubscribeLocalEvent]
    private void AddInteractionsVerb(Entity<InteractionsComponent> ent, ref GetVerbsEvent<AlternativeVerb> args)
    {
        if (!HasComp<UserInterfaceComponent>(args.User))
            if (!_ui.HasUi(args.User, InteractionWindowUiKey.Key))
                return;

        if (_mobState.IsIncapacitated(args.Target) || _mobState.IsIncapacitated(args.User))
            return;

        if (!args.CanAccess || !args.CanInteract || !args.CanComplexInteract)
            return;

        var user = args.User;
        var target = args.Target;

        AlternativeVerb verb = new()
        {
            ExecutionEventArgs = new OpenInteractionsPanelServerEvent(user, target),
            Text = Loc.GetString("verb-interactions-open"),
            Priority = -1
        };

        args.Verbs.Add(verb);
    }
}

/// <summary>
/// Локальное серверное событие открытия панели взаимодействий при нажатии на верб.
/// </summary>
public sealed class OpenInteractionsPanelServerEvent(EntityUid user, EntityUid target) : EntityEventArgs
{
    public readonly EntityUid User = user;
    public readonly EntityUid Target = target;
}
