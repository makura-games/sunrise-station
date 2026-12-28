using Content.Shared._Sunrise.VentCraw;
using Content.Shared._Sunrise.VentCraw.Components;
using Content.Shared.Eye;
using Robust.Shared.Containers;

namespace Content.Server._Sunrise.VentCraw;

/// <summary>
/// Доставляет подпольные сущности только ползущему в трубах наблюдателю.
/// </summary>
public sealed partial class VentCrawVisibilitySystem : EntitySystem
{
    [Dependency] private SharedEyeSystem _eye = default!;

    public override void Initialize()
    {
        SubscribeLocalEvent<VentCrawlerComponent, GetVisMaskEvent>(OnGetMask);
        SubscribeLocalEvent<VentCrawlerComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<VentCrawHolderComponent, EntRemovedFromContainerMessage>(OnHolderRemoved);
        SubscribeLocalEvent<VentCrawHolderComponent, ComponentShutdown>(OnHolderShutdown);
    }

    public void SetInTube(Entity<VentCrawlerComponent> ent, bool inTube)
    {
        if (ent.Comp.InTube == inTube)
            return;

        ent.Comp.InTube = inTube;
        Dirty(ent);
        _eye.RefreshVisibilityMask(ent.Owner);
    }

    private void OnGetMask(Entity<VentCrawlerComponent> ent, ref GetVisMaskEvent args)
    {
        if (ent.Comp.InTube)
            args.VisibilityMask |= (int) VisibilityFlags.Subfloor;
    }

    private void OnShutdown(Entity<VentCrawlerComponent> ent, ref ComponentShutdown args)
    {
        SetInTube(ent, false);
    }

    private void OnHolderRemoved(Entity<VentCrawHolderComponent> ent, ref EntRemovedFromContainerMessage args)
    {
        if (args.Container == ent.Comp.Container && TryComp<VentCrawlerComponent>(args.Entity, out var crawler))
            SetInTube((args.Entity, crawler), false);
    }

    private void OnHolderShutdown(Entity<VentCrawHolderComponent> ent, ref ComponentShutdown args)
    {
        foreach (var uid in ent.Comp.Container.ContainedEntities)
        {
            if (TryComp<VentCrawlerComponent>(uid, out var crawler))
                SetInTube((uid, crawler), false);
        }
    }
}
