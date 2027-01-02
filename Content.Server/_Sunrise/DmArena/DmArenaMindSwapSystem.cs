using Content.Server.Ghost;
using Content.Server.Mind;
using Content.Shared.Ghost.Components;
using Content.Shared.Mind;
using Content.Shared.Mind.Components;
using Robust.Server.Player;
using Robust.Shared.Enums;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Server._Sunrise.DmArena;

public sealed partial class DmArenaMindSwapSystem : EntitySystem
{
    // Временная подмена разума игрока на время боя

    [Dependency] private MindSystem _mind = default!;
    [Dependency] private GhostSystem _ghost = default!;
    [Dependency] private MindExamineSystem _mindExamine = default!;
    [Dependency] private MetaDataSystem _meta = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private IPlayerManager _player = default!;

    private static readonly EntProtoId GhostPrototype = "MobObserver";

    [SubscribeLocalEvent]
    private void OnPlayerDetached(Entity<DmArenaMindSwapComponent> ent, ref PlayerDetachedEvent args)
    {
        if (args.Player.Status != SessionStatus.Disconnected)
            return;

        CleanupDisposableMind(ent, ent.Comp);
        RemComp<DmArenaMindSwapComponent>(ent);
    }

    /// <summary>
    /// Переносит сессию в новое тело с временным разумом. false, если разум не найден.
    /// </summary>
    public bool TrySwapTempMind(ICommonSession session, EntityUid newBody)
    {
        if (session.AttachedEntity is not { Valid: true } currentEntity
            || !_mind.TryGetMind(currentEntity, out var origMindId, out var origMind))
            return false;

        var userId = origMind.UserId;
        Entity<MindComponent>? newMind = null;

        try
        {
            _mind.UnVisit(origMindId, origMind);

            // Освобождаем userId для одноразового разума
            _mind.SetUserId(origMindId, null, origMind);

            newMind = _mind.CreateMind(userId, origMind.CharacterName);
            _mind.TransferTo(newMind.Value, newBody);
            _player.SetAttachedEntity(session, newBody);
        }
        catch (Exception e)
        {
            Log.Error($"Failed to swap mind of {session.Name} into {ToPrettyString(newBody)}: {e}");

            if (newMind is { } failed)
                QueueDel(failed);

            _mind.SetUserId(origMindId, userId, origMind);

            if (!TerminatingOrDeleted(currentEntity))
            {
                if (origMind.OwnedEntity != currentEntity)
                    _mind.Visit(origMindId, currentEntity, origMind);

                _player.SetAttachedEntity(session, currentEntity);
            }

            return false;
        }

        var swap = EnsureComp<DmArenaMindSwapComponent>(newBody);
        swap.OriginalMind = origMindId;
        swap.DisposableMind = newMind.Value;

        if (!TerminatingOrDeleted(currentEntity))
        {
            if (origMind.OwnedEntity == currentEntity)
                _mind.TransferTo(origMindId, null, createGhost: false, mind: origMind);

            QueueDel(currentEntity);
        }

        return true;
    }

    /// <summary>
    /// Удаляет временный разум и возвращает игрока призраком. null, если восстановить нечего.
    /// </summary>
    public EntityUid? TryRestoreAsGhost(EntityUid temporaryBody)
    {
        if (!TryComp<DmArenaMindSwapComponent>(temporaryBody, out var temp)
            || !TryComp<MindComponent>(temp.OriginalMind, out var origMind))
            return null;

        var coords = _transform.GetMapCoordinates(temporaryBody);

        CleanupDisposableMind(temporaryBody, temp);

        var ghost = Spawn(GhostPrototype, coords);

        var hasBody = origMind.OwnedEntity is { } owner && Exists(owner);
        if (hasBody)
            _mind.Visit(temp.OriginalMind, ghost, origMind);
        else
            _mind.TransferTo(temp.OriginalMind, ghost, mind: origMind);

        if (TryComp<GhostComponent>(ghost, out var ghostComp))
            _ghost.SetCanReturnToBody((ghost, ghostComp), hasBody);

        if (GetGhostName(origMind) is { } name)
            _meta.SetEntityName(ghost, FormattedMessage.EscapeText(name));

        RemComp<DmArenaMindSwapComponent>(temporaryBody);
        return ghost;
    }

    private string? GetGhostName(MindComponent mind)
    {
        if (!string.IsNullOrWhiteSpace(mind.CharacterName))
            return mind.CharacterName;

        return mind.UserId is { } userId && _player.TryGetSessionById(userId, out var session)
            ? session.Name
            : null;
    }

    /// <summary>
    /// Удаляет временный разум и возвращает игрока в прежнее тело.
    /// </summary>
    public bool TryRestoreToOriginalBody(EntityUid temporaryBody)
    {
        if (!TryComp<DmArenaMindSwapComponent>(temporaryBody, out var temp)
            || !TryComp<MindComponent>(temp.OriginalMind, out var origMind)
            || origMind.OwnedEntity is not { } originalBody
            || !Exists(originalBody))
            return false;

        CleanupDisposableMind(temporaryBody, temp);

        if (origMind.UserId is { } userId && _player.TryGetSessionById(userId, out var session))
            _player.SetAttachedEntity(session, originalBody);

        RemComp<DmArenaMindSwapComponent>(temporaryBody);
        return true;
    }

    private void CleanupDisposableMind(EntityUid temporaryBody, DmArenaMindSwapComponent temp)
    {
        if (TryComp<MindContainerComponent>(temporaryBody, out var tempContainer)
            && tempContainer.LastMindStored == temp.DisposableMind)
        {
            tempContainer.LastMindStored = null;
            Dirty(temporaryBody, tempContainer);
        }

        if (Exists(temp.DisposableMind))
        {
            if (TryComp<MindComponent>(temp.DisposableMind, out var disposable)
                && disposable.OwnedEntity is { } stray
                && stray != temporaryBody
                && HasComp<GhostComponent>(stray))
                QueueDel(stray);

            _mind.WipeMind(temp.DisposableMind);
            QueueDel(temp.DisposableMind);
        }

        if (!TryComp<MindComponent>(temp.OriginalMind, out var origMind)
            || origMind.OriginalOwnerUserId is not { } userId)
            return;

        _mind.SetUserId(temp.OriginalMind, userId);

        if (origMind.OwnedEntity is { } originalBody)
            _mindExamine.RefreshMindStatus(originalBody);
    }
}
