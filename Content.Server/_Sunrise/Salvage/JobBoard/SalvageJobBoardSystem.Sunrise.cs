using Content.Shared.Cargo.Prototypes;
using Robust.Shared.Map;

// ReSharper disable once CheckNamespace
namespace Content.Server.Salvage.JobBoard;

public sealed partial class SalvageJobBoardSystem
{
    /// <summary>
    /// Выдаёт награды рядом с проданным грузом, разделяя стековые награды по допустимому размеру стека.
    /// Вызывается только после успешного однократного завершения задания.
    /// </summary>
    private void GiveItemRewards(CargoBountyPrototype job, EntityCoordinates coordinates)
    {
        foreach (var reward in job.ItemRewards)
        {
            if (reward.Stack is { } stack)
            {
                _stack.SpawnMultipleAtPosition(stack, reward.Amount, coordinates);
                continue;
            }

            for (var i = 0; i < reward.Amount; i++)
                SpawnAtPosition(reward.Prototype!.Value, coordinates);
        }
    }
}
