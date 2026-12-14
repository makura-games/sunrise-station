using Content.Server.Administration.Managers;
using Robust.Server.GameObjects;
using Robust.Shared.Player;

namespace Content.Server.Administration.Commands;

// Дополнение команды aghost для подписи имени призрака административной должностью.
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
                ("name", ghostName)));
    }
}
