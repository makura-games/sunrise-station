using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.FixedPoint;
using Content.Server.Medical.Components;

namespace Content.Server.Medical;

public sealed partial class HealthAnalyzerSystem
{
    /* Сбор посторонних реагентов из кровотока пациента для отображения в окне продвинутого анализатора здоровья. */

    /// <summary>
    /// Копирует вещества, не входящие в эталонный состав крови пациента, в список результатов сканирования,
    /// суммируя объёмы реагентов с одинаковым прототипом.
    /// </summary>
    /// <param name="blood">Текущий раствор крови пациента.</param>
    /// <param name="referenceBlood">Эталонный раствор крови для вида пациента.</param>
    /// <param name="reagents">Список для заполнения обнаруженными препаратами.</param>
    private static void CollectForeignReagents(Solution blood, Solution referenceBlood, List<ReagentQuantity> reagents)
    {
        var totals = new Dictionary<string, FixedPoint2>();

        foreach (var reagent in blood.Contents)
        {
            if (reagent.Quantity <= 0)
                continue;

            var isBloodReagent = false;

            foreach (var bloodReagent in referenceBlood.Contents)
            {
                if (bloodReagent.Reagent.Prototype != reagent.Reagent.Prototype)
                    continue;

                isBloodReagent = true;
                break;
            }

            if (isBloodReagent)
                continue;

            var prototype = reagent.Reagent.Prototype;
            totals[prototype] = totals.GetValueOrDefault(prototype) + reagent.Quantity;
        }

        foreach (var (prototype, quantity) in totals)
        {
            reagents.Add(new ReagentQuantity(prototype, quantity));
        }
    }
    /// <summary>
    /// Устанавливает флаг отображения посторонних реагентов в кровотоке для указанного анализатора здоровья.
    /// </summary>
    /// <param name="uid">Сущность анализатора здоровья.</param>
    /// <param name="showReagents">Значение флага отображения реагентов.</param>
    /// <param name="component">Компонент анализатора здоровья (опционально).</param>
    public void SetShowReagents(EntityUid uid, bool showReagents, HealthAnalyzerComponent? component = null)
    {
        if (!Resolve(uid, ref component, false))
            return;

        component.ShowReagents = showReagents;
    }
}
