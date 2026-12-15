using Content.Sunrise.Interfaces.Shared;

namespace Content.Client._Sunrise.Sheetlets;

/// <summary>
/// Цвета редкости предметов спонсорского инвентаря и соответствующие им классы стилей.
/// </summary>
public static class SponsorInventoryPalette
{
    public static readonly Color RarityStandard = Color.FromHex("#8C99A6");
    public static readonly Color RarityRare = Color.FromHex("#4C9BE8");
    public static readonly Color RarityMythic = Color.FromHex("#B26BF0");
    public static readonly Color RarityLegendary = Color.FromHex("#F0B23C");

    // Цвет пояснения у приостановленной записи владения, совпадает с подсказкой палитры.
    public static readonly Color SuspendedText = Color.FromHex("#D7B45F");

    public static Color GetRarityColor(SponsorInventoryRarity rarity)
    {
        return rarity switch
        {
            SponsorInventoryRarity.Rare => RarityRare,
            SponsorInventoryRarity.Mythic => RarityMythic,
            SponsorInventoryRarity.Legendary => RarityLegendary,
            _ => RarityStandard,
        };
    }

    public static string GetRarityStyleClass(SponsorInventoryRarity rarity)
    {
        return rarity switch
        {
            SponsorInventoryRarity.Rare => SunriseStyleClass.SponsorInventoryRarityRare,
            SponsorInventoryRarity.Mythic => SunriseStyleClass.SponsorInventoryRarityMythic,
            SponsorInventoryRarity.Legendary => SunriseStyleClass.SponsorInventoryRarityLegendary,
            _ => SunriseStyleClass.SponsorInventoryRarityStandard,
        };
    }
}
