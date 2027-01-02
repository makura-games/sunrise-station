using Content.Shared.Popups;
using Content.Shared.Storage.Components;
using Robust.Shared.Localization;

// ReSharper disable once CheckNamespace
namespace Content.Shared.Storage.EntitySystems;

public abstract partial class SharedEntityStorageSystem
{
    private (EntityUid Storage, EntityUid? User, LocId? Rejection)? _closingContents;

    /// <summary>Возвращает инициатора текущей вставки при закрытии указанного хранилища.</summary>
    public bool TryGetClosingUser(EntityUid storage, out EntityUid? user)
    {
        user = null;
        if (_closingContents is not { } close || close.Storage != storage)
            return false;

        user = close.User;
        return true;
    }

    /// <summary>Задаёт одно предупреждение для игрока, закрывающего хранилище.</summary>
    public void ReportCloseRejection(EntityUid storage, LocId message)
    {
        if (_closingContents is { } close && close.Storage == storage && close.Rejection == null)
            _closingContents = (storage, close.User, message);
    }

    private void InsertClosingContents(Entity<EntityStorageComponent> storage, StorageBeforeCloseEvent args)
    {
        var previousClose = _closingContents;
        _closingContents = (storage.Owner, args.User, null);
        LocId? rejection;
        try
        {
            foreach (var entity in args.Contents)
            {
                if (!args.BypassChecks.Contains(entity) && !CanInsert(entity, storage.Owner, storage.Comp))
                    continue;

                if (!AddToContents(entity, storage.Owner, storage.Comp))
                    continue;

                if (storage.Comp.Contents.ContainedEntities.Count >= storage.Comp.Capacity)
                    break;
            }
        }
        finally
        {
            rejection = _closingContents?.Rejection;
            _closingContents = previousClose;
        }

        if (args.User is { } user && rejection is { } message)
            Popup.PopupEntity(Loc.GetString(message), storage.Owner, user, PopupType.MediumCaution);
    }
}
