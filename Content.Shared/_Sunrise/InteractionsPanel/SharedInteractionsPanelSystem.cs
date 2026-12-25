using Content.Shared._Sunrise.InteractionsPanel.Data.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Verbs;
using Robust.Shared.Utility;

namespace Content.Shared._Sunrise.InteractionsPanel;

/// <summary>
/// Общая система панели взаимодействий для мгновенного отображения кнопки в контекстном меню.
/// </summary>
public abstract partial class SharedInteractionsPanelSystem : EntitySystem
{
    [Dependency] private MobStateSystem _mobState = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<InteractionsComponent, GetVerbsEvent<AlternativeVerb>>(AddInteractionsVerb);
    }

    private void AddInteractionsVerb(Entity<InteractionsComponent> ent, ref GetVerbsEvent<AlternativeVerb> args)
    {
        if (!TryComp<UserInterfaceComponent>(args.User, out var interfaceComponent))
            return;

        if (_mobState.IsIncapacitated(args.Target) || _mobState.IsIncapacitated(args.User))
            return;

        if (!args.CanAccess || !args.CanInteract || !args.CanComplexInteract)
            return;

        var user = args.User;
        var target = args.Target;

        AlternativeVerb verb = new()
        {
            Act = () => OnInteractVerb((user, interfaceComponent), target),
            Text = Loc.GetString("verb-interactions-open"),
            Icon = new SpriteSpecifier.Rsi(new ResPath("_Sunrise/Objects/Fun/Cards/poker_cards_classic.rsi"), "heart"),
            Priority = -1
        };

        args.Verbs.Add(verb);
    }

    /// <summary>
    /// Вызывается при нажатии на кнопку взаимодействия.
    /// </summary>
    protected virtual void OnInteractVerb(Entity<UserInterfaceComponent> user, EntityUid target)
    {
    }
}
