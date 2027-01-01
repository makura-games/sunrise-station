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
    [Dependency] private IPrototypeManager _proto = default!;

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
        var cfg = _proto.Index(comp.Config);
        if (comp.SeverityStage < cfg.MinFlavorHallucinationStage ||
            comp.SeverityStage > cfg.MaxSeverityStage ||
            _status.HasStatusEffect(ent.Owner, cfg.SuppressionStatusEffect))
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
    /// <summary>
    /// Проверяет, может ли персонаж в текущем состоянии получить эпизод галлюцинации.
    /// </summary>
    public bool CanTriggerEpisode(Entity<SchizophreniaComponent> ent)
    {
        return !_mobState.IsIncapacitated(ent.Owner);
    }
}
