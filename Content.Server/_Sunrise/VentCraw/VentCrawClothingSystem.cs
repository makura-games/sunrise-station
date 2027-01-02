using Content.Shared._Sunrise.VentCraw;
using Content.Shared._Sunrise.VentCraw.Components;
using Content.Shared.Clothing;

namespace Content.Server._Sunrise.VentCraw;

public sealed partial class VentCrawClothingSystem : EntitySystem
{
    [SubscribeLocalEvent]
    private void OnClothingEquip(Entity<VentCrawClothingComponent> ent, ref ClothingGotEquippedEvent args)
    {
        if (!HasComp<VentCrawlerComponent>(args.Wearer))
            AddComp<VentCrawlerComponent>(args.Wearer).Clothing = ent.Owner;
    }

    [SubscribeLocalEvent]
    private void OnClothingUnequip(Entity<VentCrawClothingComponent> ent, ref ClothingGotUnequippedEvent args)
    {
        if (TryComp<VentCrawlerComponent>(args.Wearer, out var crawler) && crawler.Clothing == ent.Owner)
            RemComp(args.Wearer, crawler);
    }
}
