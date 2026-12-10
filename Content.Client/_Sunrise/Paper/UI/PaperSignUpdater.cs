using Content.Client._Sunrise.Paper.UI;
using Content.Client.Paper.UI;
using Content.Shared._Sunrise.Paper;
using Robust.Client.UserInterface;
using Robust.Shared.GameStates;
using static Content.Shared.Paper.PaperComponent;

namespace Content.Client._Sunrise.Paper;

public sealed partial class ClientPaperSignSystem : EntitySystem
{
    [Dependency] private SharedUserInterfaceSystem _ui = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<PaperSignComponent, PaperSaveRejectedMessage>(OnSaveRejected);
        SubscribeLocalEvent<PaperSignComponent, AfterAutoHandleStateEvent>(OnAfterState);
        SubscribeLocalEvent<ForgedSignatureComponent, AfterAutoHandleStateEvent>(OnAfterForgedState);
    }

    private void OnSaveRejected(Entity<PaperSignComponent> ent, ref PaperSaveRejectedMessage args)
    {
        if (!_ui.TryGetOpenUi<PaperBoundUserInterface>(ent.Owner, PaperUiKey.Key, out var bui))
            return;

        bui.HandleSaveRejected();
    }

    private void OnAfterState(Entity<PaperSignComponent> ent, ref AfterAutoHandleStateEvent args)
    {
        if (!_ui.TryGetOpenUi<PaperBoundUserInterface>(ent.Owner, PaperUiKey.Key, out var bui))
            return;

        bui.RefreshSignatures();
    }

    private void OnAfterForgedState(Entity<ForgedSignatureComponent> ent, ref AfterAutoHandleStateEvent args)
    {
        if (!_ui.TryGetOpenUi<ForgedSignatureBoundUserInterface>(ent.Owner, ForgedSignatureUiKey.Key, out var bui))
            return;

        bui.RefreshSignature(ent.Comp.ForgedName);
    }
}
