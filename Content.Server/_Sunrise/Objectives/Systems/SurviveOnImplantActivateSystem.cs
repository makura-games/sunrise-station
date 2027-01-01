using Content.Server._Sunrise.Objectives.Components;
using Content.Shared.Implants.Components;
using Content.Shared.Mind;
using Content.Shared.Trigger.Systems;

namespace Content.Server._Sunrise.Objectives.Systems;

/// <summary>
/// Засчитывает цель «выжить», когда игрок сам активирует имплант, удаляющий владельца (например, редспейс-имплант).
/// </summary>
public sealed partial class SurviveOnImplantActivateSystem : EntitySystem
{
    // Серверная часть: отслеживает ручную активацию импланта и помечает разум как выживший.
    [Dependency] private SharedMindSystem _mind = default!;

    /// <inheritdoc/>
    public override void Initialize()
    {
        base.Initialize();

        // Подписываемся после триггера импланта: тот ставит владельца в очередь на удаление (PredictedQueueDel),
        // поэтому тело живо до конца тика и мы можем убедиться, что срабатывание не было заблокировано.
        SubscribeLocalEvent<SurviveOnImplantActivateComponent, ActivateImplantEvent>(
            OnActivateImplant,
            after: [typeof(TriggerOnActivateImplantSystem)]);
    }

    /// <summary>
    /// Помечает разум игрока, активировавшего имплант.
    /// </summary>
    private void OnActivateImplant(Entity<SurviveOnImplantActivateComponent> ent, ref ActivateImplantEvent args)
    {
        if (!EntityManager.IsQueuedForDeletion(args.Performer) ||
            !_mind.TryGetMind(args.Performer, out var mindId, out _))
            return;

        EnsureComp<ImplantSurvivedMindComponent>(mindId);
    }
}
