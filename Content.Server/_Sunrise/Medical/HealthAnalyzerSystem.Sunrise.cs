using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.FixedPoint;

namespace Content.Server.Medical;

public sealed partial class HealthAnalyzerSystem
{
    /* Сбор посторонних реагентов из кровотока пациента для отображения в окне анализатора здоровья. */

    /// <summary>
    /// Копирует вещества, не входящие в эталонный состав крови пациента, в список результатов сканирования,
    /// суммируя объёмы реагентов с одинаковым прототипом (например, при переливании крови с разной ДНК).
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
}
