using Content.Shared.Mind;
using Content.Shared.Whitelist;

namespace Content.Server._Sunrise.Soul;

/// <summary>
/// Создаёт тело по прототипу оболочки и переносит в него разум из сосуда.
/// После успешного переноса расходует оболочку и сосуд согласно настройкам.
/// </summary>
public sealed partial class SoulConstructSystem : EntitySystem
{
    [Dependency] private SharedMindSystem _mind = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private EntityWhitelistSystem _whitelist = default!;

    /// <summary>Создаёт тело и переносит в него разум из допустимого сосуда.</summary>
    /// <returns>true, если новое тело получило исходный разум.</returns>
    /// <remarks>Оболочка и сосуд расходуются согласно настройкам только после успешного переноса.</remarks>
    public bool TryCreateBody(Entity<SoulConstructComponent?> shell, EntityUid vessel, out EntityUid body)
    {
        body = default;
        if (!CanCreateBody(shell, vessel, out var mindId) || !Resolve(shell, ref shell.Comp))
            return false;

        body = Spawn(shell.Comp.BodyPrototype, _transform.GetMoverCoordinates(shell.Owner));
        _mind.TransferTo(mindId, body, ghostCheckOverride: shell.Comp.GhostCheckOverride);

        // Расходуем исходные сущности только после успешного переноса.
        if (!_mind.TryGetMind(body, out var transferredMind, out _) || transferredMind != mindId)
        {
            QueueDel(body);
            body = default;
            return false;
        }

        if (shell.Comp.ConsumeVessel && vessel != shell.Owner)
            QueueDel(vessel);
        if (shell.Comp.ConsumeShell)
            QueueDel(shell.Owner);
        return true;
    }

    /// <summary>Проверяет доступность оболочки и сосуда, допуск сосуда и наличие разума для переноса.</summary>
    /// <remarks>Если сосуд и оболочка различаются, оболочка должна быть свободна от разума.</remarks>
    public bool CanCreateBody(Entity<SoulConstructComponent?> shell, EntityUid vessel, out EntityUid mindId)
    {
        mindId = default;
        return !TerminatingOrDeleted(shell.Owner) && !EntityManager.IsQueuedForDeletion(shell.Owner) &&
               !TerminatingOrDeleted(vessel) && !EntityManager.IsQueuedForDeletion(vessel) &&
               Resolve(shell, ref shell.Comp, false) &&
               !_whitelist.IsWhitelistFail(shell.Comp.VesselWhitelist, vessel) &&
               (shell.Owner == vessel || !_mind.TryGetMind(shell.Owner, out _, out _)) &&
               _mind.TryGetMind(vessel, out mindId, out _);
    }
}
