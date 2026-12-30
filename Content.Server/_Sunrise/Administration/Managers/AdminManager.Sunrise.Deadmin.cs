using Content.Shared.Administration;
using Robust.Shared.Network;

// ReSharper disable once CheckNamespace
namespace Content.Server.Administration.Managers;

public sealed partial class AdminManager
{
    // Хранение состояния deadmin в памяти для хостов и внешних (Stellar) админов между переподключениями.

    /// <summary>
    /// Входы, для которых состояние deadmin не сохраняется в БД (внешние права Stellar и специальные входы вроде
    /// <c>loginlocal</c> без строки в БД), и которые сделали deadmin, но ещё не сделали readmin.
    /// Без этого списка при переподключении или перезагрузке прав админка снова включалась.
    /// Список живёт до перезапуска сервера.
    /// </summary>
    private readonly HashSet<NetUserId> _deadminnedUsers = new();

    /// <summary>
    /// Запоминает, что админ сделал deadmin, или забывает это после readmin / promotehost.
    /// </summary>
    private void SetDeadminned(NetUserId userId, bool deadminned)
    {
        if (deadminned)
            _deadminnedUsers.Add(userId);
        else
            _deadminnedUsers.Remove(userId);
    }

    /// <summary>
    /// Выключает загруженные права, если админ сделал deadmin до переподключения или перезагрузки прав.
    /// </summary>
    private void ApplyDeadminned(NetUserId userId, AdminData data)
    {
        if (_deadminnedUsers.Contains(userId))
            data.Active = false;
    }
}
