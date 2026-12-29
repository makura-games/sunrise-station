using Content.Shared.Nutrition;
using Content.Shared.Nutrition.EntitySystems;
using Content.Shared.StatusEffectNew;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Shared._Sunrise.Schizophrenia;

/// <summary>
/// Общая система обработки симптомов шизофрении, требующих синхронного предсказания на клиенте и сервере.
/// </summary>
public sealed partial class SharedSchizophreniaSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private StatusEffectsSystem _status = default!;

    public override void Update(float frameTime)
    {
        base.Update(frameTime);
        UpdateHallucinations(frameTime);
    }

    [SubscribeLocalEvent]
    private void OnFlavorProfileModify(Entity<SchizophreniaComponent> ent, ref FlavorProfileModificationEvent args)
    {
        if (args.Flavors.Count == 0)
            return;

        var comp = ent.Comp;
        if (comp.SeverityStage < comp.MinFlavorHallucinationStage ||
            comp.SeverityStage > comp.MaxSeverityStage ||
            _status.HasStatusEffect(ent.Owner, comp.SuppressionStatusEffect))
        {
            return;
        }

        // Отмечаем на сервере, что в этом тике произошёл укус/глоток и нужно перебросить вкус на следующий раз
        comp.NeedsFlavorReroll = true;

        if (comp.NextHallucinationFlavor == null)
            return;

        args.Flavors.Clear();
        args.Flavors.Add(comp.NextHallucinationFlavor.Value);
    }
}
