using Content.Server._Sunrise.Disease.Components;
using Content.Shared._Sunrise.Disease.Events;
using Content.Shared._Sunrise.Disease.Prototypes;
using Robust.Shared.Prototypes;

namespace Content.Server._Sunrise.Disease.Systems;

// Часть системы про лечение: прогресс лекарств, снятие симптомов, подавление и мгновенное исцеление.
public sealed partial class DiseaseSystem
{
    /// <summary>
    /// Запускает постепенное выздоровление: болезнь откатывается по стадиям, теряя симптомы, пока не исчезнет.
    /// </summary>
    /// <param name="reason"><see cref="DiseaseCureReason.Treatment"/> и <see cref="DiseaseCureReason.Natural"/> в конце дают иммунитет.</param>
    /// <returns>False, если носитель не болен этой болезнью или она уже отступает.</returns>
    public bool TryBeginRecovery(Entity<DiseaseCarrierComponent?> ent, EntityUid disease, DiseaseCureReason reason)
    {
        if (!TryGetDisease(ent, disease, out var instance) || instance.Recovering)
            return false;

        BeginRecovery(ent.Owner, instance, reason);
        return true;
    }

    /// <summary>
    /// Мгновенно удаляет болезнь у носителя, минуя постепенное выздоровление.
    /// </summary>
    /// <returns>False, если носитель не болен этой болезнью.</returns>
    public bool TryCure(Entity<DiseaseCarrierComponent?> ent, EntityUid disease, DiseaseCureReason reason)
    {
        if (!_carrierQuery.Resolve(ent, ref ent.Comp, false))
            return false;

        var index = IndexOf(ent.Comp, disease);
        if (index < 0)
            return false;

        Cure((ent.Owner, ent.Comp), index, reason);
        return true;
    }

    /// <summary>
    /// Мгновенно удаляет все болезни носителя.
    /// </summary>
    public void CureAll(Entity<DiseaseCarrierComponent?> ent, DiseaseCureReason reason)
    {
        if (!_carrierQuery.Resolve(ent, ref ent.Comp, false))
            return;

        for (var i = ent.Comp.Diseases.Count - 1; i >= 0; i--)
        {
            if (i >= ent.Comp.Diseases.Count)
                continue;

            Cure((ent.Owner, ent.Comp), i, reason);
        }
    }

    /// <summary>
    /// Добавляет прогресс лечения подходящим болезням. Болезни, достигшие порога, начинают отступать.
    /// </summary>
    /// <param name="amount">Добавляемый прогресс.</param>
    /// <param name="diseases">Целевые болезни. Приоритетнее <paramref name="classification"/>.</param>
    /// <param name="classification">Целевой класс болезней. Если оба фильтра пусты, затрагиваются все болезни.</param>
    public void AddCureProgress(
        Entity<DiseaseCarrierComponent?> ent,
        float amount,
        List<ProtoId<DiseasePrototype>>? diseases = null,
        DiseaseClassification? classification = null)
    {
        if (amount <= 0f || !_carrierQuery.Resolve(ent, ref ent.Comp, false))
            return;

        // Индексный обход: подписчики DiseaseRecoveryStartedEvent могут менять список болезней.
        for (var i = ent.Comp.Diseases.Count - 1; i >= 0; i--)
        {
            if (i >= ent.Comp.Diseases.Count)
                continue;

            var instance = ent.Comp.Diseases[i];
            if (instance.Recovering ||
                !_registry.TryGetData(instance.Disease, out var proto) ||
                !MatchesFilter(instance.Disease, proto, diseases, classification))
            {
                continue;
            }

            AddProgress(ent.Owner, instance, proto, amount, DiseaseCureReason.Treatment);
        }
    }

    /// <summary>
    /// Доливает прогресс лечения одной болезни и запускает выздоровление, если набран порог.
    /// </summary>
    /// <param name="reason">Причина выздоровления: от неё зависит, выдадут ли иммунитет.</param>
    private void AddProgress(
        EntityUid uid,
        DiseaseInstance instance,
        DiseaseDefinitionComponent proto,
        float amount,
        DiseaseCureReason reason)
    {
        instance.CureProgress += amount;
        if (instance.CureProgress >= proto.CureThreshold)
            BeginRecovery(uid, instance, reason);
    }

    /// <summary>
    /// Добавляет время снятия симптомов подходящим болезням.
    /// В отличие от подавления, не влияет ни на развитие болезни, ни на её заразность.
    /// </summary>
    /// <param name="duration">Добавляемое время облегчения.</param>
    /// <param name="maxDuration">Верхний предел накопленного времени облегчения.</param>
    /// <param name="diseases">Целевые болезни. Приоритетнее <paramref name="classification"/>.</param>
    /// <param name="classification">Целевой класс болезней. Если оба фильтра пусты, затрагиваются все болезни.</param>
    /// <returns>True, если симптомы сняты хотя бы у одной болезни.</returns>
    public bool TryRelieve(
        Entity<DiseaseCarrierComponent?> ent,
        TimeSpan duration,
        TimeSpan maxDuration,
        List<ProtoId<DiseasePrototype>>? diseases = null,
        DiseaseClassification? classification = null)
    {
        if (duration <= TimeSpan.Zero || !_carrierQuery.Resolve(ent, ref ent.Comp, false))
            return false;

        var relieved = false;
        foreach (var instance in ent.Comp.Diseases)
        {
            if (!_registry.TryGetData(instance.Disease, out var proto) ||
                !MatchesFilter(instance.Disease, proto, diseases, classification))
            {
                continue;
            }

            instance.ReliefRemaining = Accumulate(instance.ReliefRemaining, duration, maxDuration);
            relieved = true;
        }

        return relieved;
    }

    /// <summary>
    /// Добавляет время подавления подходящим болезням.
    /// </summary>
    /// <param name="duration">Добавляемое время подавления.</param>
    /// <param name="maxDuration">Верхний предел накопленного времени подавления.</param>
    /// <param name="diseases">Целевые болезни. Приоритетнее <paramref name="classification"/>.</param>
    /// <param name="classification">Целевой класс болезней. Если оба фильтра пусты, затрагиваются все болезни.</param>
    /// <returns>True, если подавлена хотя бы одна болезнь.</returns>
    public bool TrySuppress(
        Entity<DiseaseCarrierComponent?> ent,
        TimeSpan duration,
        TimeSpan maxDuration,
        List<ProtoId<DiseasePrototype>>? diseases = null,
        DiseaseClassification? classification = null)
    {
        if (duration <= TimeSpan.Zero || !_carrierQuery.Resolve(ent, ref ent.Comp, false))
            return false;

        var suppressed = false;
        foreach (var instance in ent.Comp.Diseases)
        {
            if (!_registry.TryGetData(instance.Disease, out var proto) ||
                !MatchesFilter(instance.Disease, proto, diseases, classification))
            {
                continue;
            }

            instance.SuppressionRemaining = Accumulate(instance.SuppressionRemaining, duration, maxDuration);
            suppressed = true;
        }

        return suppressed;
    }

    /// <summary>
    /// Подходит ли болезнь под фильтр лекарства.
    /// </summary>
    /// <remarks>
    /// Лекарства перечисляют архетипы, а не конкретные штаммы: сравнивается прототип, из которого собран штамм.
    /// </remarks>
    private static bool MatchesFilter(
        EntityUid id,
        DiseaseDefinitionComponent data,
        List<ProtoId<DiseasePrototype>>? diseases,
        DiseaseClassification? classification)
    {
        if (diseases is { Count: > 0 })
            return data.SourcePrototype is { } template && diseases.Contains(template);

        return classification == null || data.Classification == classification;
    }

    private static TimeSpan Accumulate(TimeSpan current, TimeSpan duration, TimeSpan maxDuration)
    {
        var total = current + duration;
        return total > maxDuration ? maxDuration : total;
    }
}
