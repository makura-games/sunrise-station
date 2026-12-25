using Content.Shared._Sunrise.InteractionsPanel;
using Content.Shared._Sunrise.InteractionsPanel.Data.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Verbs;
using Robust.Shared.Utility;

namespace Content.Client._Sunrise.InteractionsPanel;

/// <summary>
/// Клиентская система панели взаимодействий для мгновенного отображения пункта в меню без зависимости от локали.
/// </summary>
public sealed partial class ClientInteractionsPanelSystem : EntitySystem
{
    [Dependency] private MobStateSystem _mobState = default!;

    private static readonly SpriteSpecifier VerbIcon =
        new SpriteSpecifier.Rsi(new ResPath("_Sunrise/Objects/Fun/Cards/poker_cards_classic.rsi"), "heart");

    [SubscribeLocalEvent]
    private void OnGetAlternativeVerbs(Entity<InteractionsComponent> ent, ref GetVerbsEvent<AlternativeVerb> args)
    {
        if (!HasComp<UserInterfaceComponent>(args.User) ||
            !args.CanAccess || !args.CanInteract || !args.CanComplexInteract ||
            _mobState.IsIncapacitated(args.Target) || _mobState.IsIncapacitated(args.User))
            return;

        var target = args.Target;
        args.Verbs.Add(new AlternativeVerb
        {
            Act = () => RaiseNetworkEvent(new OpenInteractionsPanelEvent(GetNetEntity(target))),
            Text = Loc.GetString("verb-interactions-open"),
            Icon = VerbIcon,
            Priority = -1,
            ClientExclusive = true
        });
    }
}
