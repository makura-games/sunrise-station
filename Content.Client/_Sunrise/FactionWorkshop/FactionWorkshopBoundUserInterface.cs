using Content.Client._Sunrise.FactionWorkshop.UI;
using Content.Shared._Sunrise.FactionWorkshop;
using Content.Shared.Materials;

namespace Content.Client._Sunrise.FactionWorkshop;

public sealed partial class FactionWorkshopBoundUserInterface : BoundUserInterface
{
    [Dependency] private IEntityManager _entMan = default!;

    private FactionWorkshopWindow? _window;

    public FactionWorkshopBoundUserInterface(EntityUid owner, Enum uiKey) : base(owner, uiKey)
    {
        IoCManager.InjectDependencies(this);
    }

    protected override void Open()
    {
        base.Open();

        if (!_entMan.TryGetComponent<FactionWorkshopComponent>(Owner, out var workshop))
            return;

        _entMan.TryGetComponent<MaterialStorageComponent>(Owner, out var storage);

        _window = new FactionWorkshopWindow();
        _window.OnClose += Close;
        _window.SetWorkshop(Owner, workshop, storage, State as FactionWorkshopBoundUserInterfaceState);
        _window.OnCraftRequested += recipe =>
        {
            SendMessage(new FactionWorkshopCraftMessage(recipe.ID));
        };
        _window.OnDispenseRequested += () =>
        {
            SendMessage(new FactionWorkshopDispenseMessage());
        };
        _window.OpenCentered();
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);

        if (!disposing)
            return;

        _window?.Close();
    }

    protected override void UpdateState(BoundUserInterfaceState state)
    {
        base.UpdateState(state);

        if (_window == null)
            return;

        _entMan.TryGetComponent<FactionWorkshopComponent>(Owner, out var workshop);
        _entMan.TryGetComponent<MaterialStorageComponent>(Owner, out var storage);
        _window.UpdateState(workshop, storage, state as FactionWorkshopBoundUserInterfaceState);
    }
}
