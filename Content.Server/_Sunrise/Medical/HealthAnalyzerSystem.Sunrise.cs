using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.Reagent;

namespace Content.Server.Medical;

public sealed partial class HealthAnalyzerSystem
{
    /* Сбор посторонних реагентов из кровотока пациента для отображения в окне анализатора здоровья. */

    /// <summary>
    /// Копирует вещества, не входящие в эталонный состав крови пациента, в список результатов сканирования.
    /// Сравнение по прототипу позволяет исключить естественную кровь разных рас из списка препаратов.
    /// </summary>
    /// <param name="blood">Текущий раствор крови пациента.</param>
    /// <param name="referenceBlood">Эталонный раствор крови для вида пациента.</param>
    /// <param name="reagents">Список для заполнения обнаруженными препаратами.</param>
    private static void CollectForeignReagents(Solution blood, Solution referenceBlood, List<ReagentQuantity> reagents)
    {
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

            if (!isBloodReagent)
                reagents.Add(new ReagentQuantity(reagent.Reagent.Prototype, reagent.Quantity));
        }
    }
}
