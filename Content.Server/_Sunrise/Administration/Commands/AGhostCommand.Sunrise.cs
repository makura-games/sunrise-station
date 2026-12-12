using Content.Server.Administration.Managers;
using Robust.Server.GameObjects;
using Robust.Shared.Player;

namespace Content.Server.Administration.Commands;

public sealed partial class AGhostCommand
{
    // Оформляет имя агоста его административной должностью.
    [Dependency] private IAdminManager _admin = default!;

    private void ApplyAdminTitle(ICommonSession player, EntityUid ghost, MetaDataSystem metaDataSystem)
    {
        if (_admin.GetAdminData(player)?.Title is not { } adminTitle
            || string.IsNullOrWhiteSpace(adminTitle))
        {
            return;
        }

        var ghostName = _entities.GetComponent<MetaDataComponent>(ghost).EntityName;
        metaDataSystem.SetEntityName(ghost, LocalizationManager.GetString("admin-ghost-name-with-title",
            ("title", adminTitle),
            ("name", ghostName)));
    }
}
