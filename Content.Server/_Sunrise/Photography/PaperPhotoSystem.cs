using Content.Shared.Paper;
using Robust.Server.GameObjects;

namespace Content.Server._Sunrise.Photography;

public sealed partial class PaperPhotoSystem : EntitySystem
{
    [Dependency] private UserInterfaceSystem _ui = default!;
    [Dependency] private PhotoStoreSystem _store = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<PaperComponent, PhotoCanAddEvent>(OnCanAdd);
        SubscribeLocalEvent<PaperComponent, PhotoAccessEvent>(OnAccess);
    }

    private void OnCanAdd(Entity<PaperComponent> ent, ref PhotoCanAddEvent args)
    {
        if (args.Source == PhotoSource.Paper)
            args.Allowed = _store.Count(ent) == 0;
    }

    private void OnAccess(Entity<PaperComponent> ent, ref PhotoAccessEvent args)
    {
        if (args.Source == PhotoSource.Paper && !args.Forward && ent.Comp.PhotoHeader == args.Link)
            args.Allowed = _ui.IsUiOpen(ent.Owner, PaperComponent.PaperUiKey.Key, args.User);
    }
}
