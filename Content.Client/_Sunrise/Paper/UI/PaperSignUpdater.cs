using Content.Client.Paper.UI;
using Content.Shared._Sunrise.Paper;
using Robust.Client.UserInterface;
using Robust.Shared.GameStates;
using static Content.Shared.Paper.PaperComponent;

namespace Content.Client._Sunrise.Paper;

public sealed class ClientPaperSignSystem : EntitySystem
{
    [Dependency] private readonly SharedUserInterfaceSystem _ui = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<PaperSignComponent, AfterAutoHandleStateEvent>(OnAfterState);
    }

    private void OnAfterState(Entity<PaperSignComponent> ent, ref AfterAutoHandleStateEvent args)
    {
        if (!_ui.TryGetOpenUi<PaperBoundUserInterface>(ent.Owner, PaperUiKey.Key, out var bui))
            return;

        bui.RefreshSignatures();
    }
}
