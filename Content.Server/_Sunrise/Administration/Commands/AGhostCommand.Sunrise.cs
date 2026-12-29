using Content.Server.Administration.Managers;
using Content.Server.Administration.Systems;
using Robust.Shared.Player;

// ReSharper disable once CheckNamespace
namespace Content.Server.Administration.Commands;

/// <summary>
/// Дополнение команды aghost для подписи имени призрака административной должностью.
/// </summary>
public sealed partial class AGhostCommand
{
    [Dependency] private IAdminManager _admin = default!;

    /// <summary>
    /// Добавляет административную должность к имени призрака, если она задана.
    /// </summary>
    private void ApplyAdminTitle(ICommonSession player, EntityUid ghost, MetaDataSystem metaDataSystem)
    {
        if (_admin.GetAdminData(player)?.Title is not { } adminTitle
            || string.IsNullOrWhiteSpace(adminTitle))
        {
            return;
        }

        var ghostName = _entities.GetComponent<MetaDataComponent>(ghost).EntityName;
        metaDataSystem.SetEntityName(
            ghost,
            Loc.GetString(
                "admin-ghost-name-with-title",
                ("title", adminTitle),
                ("name", ghostName)),
            raiseEvents: false);

        // При raiseEvents: false не отправляется EntityRenamedEvent, поэтому обновляем список игроков вручную.
        _entities.System<AdminSystem>().UpdatePlayerList(player);
    }
}
