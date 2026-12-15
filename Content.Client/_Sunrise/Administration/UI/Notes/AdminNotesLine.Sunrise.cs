using System.Text;
using Content.Shared._Sunrise.Administration;
using Robust.Shared.Prototypes;

#pragma warning disable IDE0130 // Пространство имён совпадает с расширяемым классом
namespace Content.Client.Administration.UI.Notes;

public sealed partial class AdminNotesLine
{
    private void AppendSunriseViolationCategory(StringBuilder sb)
    {
        if (Note.ViolationCategories.Length == 0)
            return;

        var names = BanViolationCategories.GetNames(
            IoCManager.Resolve<IPrototypeManager>(),
            IoCManager.Resolve<ILocalizationManager>(),
            Note.ViolationCategories);

        sb.Append(Loc.GetString(
            "admin-notes-violation-category",
            ("category", names),
            ("count", Note.ViolationCategories.Length)));
    }
}
