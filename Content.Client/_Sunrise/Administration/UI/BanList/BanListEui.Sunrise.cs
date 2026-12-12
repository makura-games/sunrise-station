using Content.Shared._Sunrise.Administration;
using Content.Shared.Administration.BanList;
using Robust.Shared.Prototypes;

#pragma warning disable IDE0130 // Пространство имён совпадает с расширяемым классом
namespace Content.Client.Administration.UI.BanList;

public sealed partial class BanListEui
{
    private static string FormatSunriseBanReason(SharedBan ban)
    {
        if (ban.ViolationCategories.Length == 0)
            return ban.Reason;

        var names = BanViolationCategories.GetNames(
            IoCManager.Resolve<IPrototypeManager>(),
            IoCManager.Resolve<ILocalizationManager>(),
            ban.ViolationCategories);

        return Loc.GetString("ban-list-violation-category", ("category", names), ("reason", ban.Reason));
    }
}
