using Content.Shared._Sunrise.BloodCult.Components;
using Content.Shared._Sunrise.RadialConstruction;

namespace Content.Client._Sunrise.BloodCult;

public sealed partial class BloodCultRadialConstructionSystem : EntitySystem
{
    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<BloodCultistComponent, RadialConstructionFilterRecipesEvent>(OnFilterRadialRecipes);
    }

    private void OnFilterRadialRecipes(EntityUid uid, BloodCultistComponent cultist, ref RadialConstructionFilterRecipesEvent args)
    {
        if (args.Category != "BloodCult" || cultist.CultType == null)
            return;

        var targetSubcategory = cultist.CultType.Value.ToString();
        args.Recipes.RemoveAll(r => r.Subcategory != null && r.Subcategory != targetSubcategory);
    }
}
