using Content.Server._Sunrise.Disease.Components;
using Content.Shared.Polymorph;

namespace Content.Server._Sunrise.Disease.Systems;

// Часть системы про превращения: болезни и иммунитет переезжают вместе с носителем в новое тело и обратно.
public sealed partial class DiseaseSystem
{
    [SubscribeLocalEvent]
    private void OnCarrierPolymorphed(Entity<DiseaseCarrierComponent> ent, ref PolymorphedEvent args)
    {
        var target = EnsureComp<DiseaseCarrierComponent>(args.NewEntity);
        if (target.Diseases.Count == 0)
            target.NextUpdate = _timing.CurTime + UpdateInterval;

        // Переносятся те же экземпляры: стадия, симптомы, прогресс лечения и таймеры не сбрасываются.
        foreach (var instance in ent.Comp.Diseases)
        {
            if (IndexOf(target, instance.Disease) < 0)
                target.Diseases.Add(instance);
        }

        // Превращение может случиться посреди обработки симптомов: пустой список и снятый компонент её останавливают.
        ent.Comp.Diseases.Clear();
        RemComp(ent, ent.Comp);
    }

    [SubscribeLocalEvent]
    private void OnImmunityPolymorphed(Entity<DiseaseImmunityComponent> ent, ref PolymorphedEvent args)
    {
        var target = EnsureComp<DiseaseImmunityComponent>(args.NewEntity);
        foreach (var (disease, expiresAt) in ent.Comp.Immunities)
        {
            if (target.Immunities.TryGetValue(disease, out var existing) &&
                (existing == null || expiresAt != null && existing >= expiresAt))
            {
                continue;
            }

            target.Immunities[disease] = expiresAt;
        }

        RemComp(ent, ent.Comp);
    }
}
