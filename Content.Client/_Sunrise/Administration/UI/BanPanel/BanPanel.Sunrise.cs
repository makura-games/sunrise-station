using System.Linq;
using Content.Client._Sunrise.Administration.UI.BanPanel;

#pragma warning disable IDE0130 // Пространство имён совпадает с расширяемым классом
namespace Content.Client.Administration.UI.BanPanel;

public sealed partial class BanPanel
{
    private readonly BanViolationCategoryPicker _violationCategoryPicker = new();

    private void InitializeSunriseViolationCategories()
    {
        ViolationCategoryContainer.AddChild(_violationCategoryPicker);
    }

    private bool TryGetSunriseViolationCategories(out string[] categories)
    {
        categories = _violationCategoryPicker.Selected.ToArray();
        if (categories.Length > 0)
            return true;

        _violationCategoryPicker.ModulateSelfOverride = Color.Red;
        Tabs.CurrentTab = (int) TabNumbers.BasicInfo;
        return false;
    }
}
