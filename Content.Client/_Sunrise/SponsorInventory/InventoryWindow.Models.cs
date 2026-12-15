namespace Content.Client._Sunrise.SponsorInventory;

public sealed partial class InventoryWindow
{
    private enum InventoryTab : byte
    {
        Equipment,
        Pets,
        Entries,
    }

    private enum InventoryPaletteSourceFilter : byte
    {
        All,
        Loadout,
        Sponsor,
    }
}
