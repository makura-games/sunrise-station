using Content.Server.Administration.Logs;
using Content.Shared._Sunrise.SponsorInventory;
using Content.Shared._Sunrise.SunriseCCVars;
using Content.Shared.Database;
using Robust.Shared.Configuration;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.Server._Sunrise.SponsorInventory;

/// <summary>
/// Удаляет эксклюзивные спонсорские вещи, созданные в обход спонсорского инвентаря.
/// </summary>
/// <remarks>
/// Проверка стоит на инициализации любой сущности, а не на точках входа: команду движка <c>spawn</c>,
/// Toolshed и копирование экипировки клонированием из контента иначе не перехватить.
/// </remarks>
public sealed partial class SponsorExclusiveSpawnGuardSystem : EntitySystem
{
    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private IConfigurationManager _cfg = default!;

    private bool _enabled;
    private int _allowedSpawnDepth;

    public override void Initialize()
    {
        base.Initialize();

        Subs.CVar(_cfg, SunriseCCVars.SponsorExclusiveSpawnGuard, value => _enabled = value, true);
        EntityManager.EntityInitialized += OnEntityInitialized;
    }

    public override void Shutdown()
    {
        base.Shutdown();

        EntityManager.EntityInitialized -= OnEntityInitialized;
    }

    /// <summary>
    /// Создаёт вещь по разрешению спонсорского инвентаря: эксклюзивная вещь при этом не удаляется.
    /// </summary>
    public EntityUid SpawnAllowed(EntProtoId prototype, EntityCoordinates coordinates)
    {
        _allowedSpawnDepth++;
        try
        {
            return Spawn(prototype, coordinates);
        }
        finally
        {
            _allowedSpawnDepth--;
        }
    }

    private void OnEntityInitialized(Entity<MetaDataComponent> ent)
    {
        // HideSpawnMenu проверяется первым: эксклюзив всегда скрыт, а обход категорий есть только у скрытых прототипов.
        if (!_enabled ||
            _allowedSpawnDepth > 0 ||
            ent.Comp.EntityPrototype is not { HideSpawnMenu: true } prototype ||
            !SponsorExclusive.IsExclusive(prototype))
        {
            return;
        }

        _adminLog.Add(LogType.EntitySpawn,
            LogImpact.High,
            $"Удалена эксклюзивная спонсорская вещь {ToPrettyString(ent.Owner):entity}, созданная не через спонсорский инвентарь");
        QueueDel(ent.Owner);
    }
}
