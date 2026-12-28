using Content.Shared.Nutrition.EntitySystems;
using Robust.Shared.Timing;

namespace Content.Shared._Sunrise.Schizophrenia;

/// <summary>
/// Общая система обработки симптомов шизофрении, требующих синхронного предсказания на клиенте и сервере.
/// </summary>
public sealed partial class SharedSchizophreniaSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;

    [SubscribeLocalEvent]
    private void OnFlavorProfileModify(Entity<SchizophreniaComponent> ent, ref FlavorProfileModificationEvent args)
    {
        if (args.Flavors.Count == 0)
            return;

        var comp = ent.Comp;
        if (comp.NextHallucinationFlavor == null ||
            comp.SeverityStage < comp.MinFlavorHallucinationStage ||
            comp.SeverityStage > comp.MaxSeverityStage ||
            _timing.CurTime < comp.SuppressionEndTime)
        {
            return;
        }

        args.Flavors.Clear();
        args.Flavors.Add(comp.NextHallucinationFlavor.Value);
    }
}
