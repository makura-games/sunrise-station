using Content.Server.Explosion.Components;
using Content.Server.Spawners.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;
using Robust.Shared.Spawners;

#pragma warning disable IDE0130
namespace Content.Server.Spawners.EntitySystems;

public sealed partial class SpawnOnDespawnSystem
{
    /* Запуск аварийного осколочного подрыва при перехвате. */

    /// <summary>Создаёт штатный аварийный эффект, если он содержит осколочную начинку.</summary>
    public bool TrySpawnShrapnelOnIntercept(EntityUid target)
    {
        if (!TryComp<SpawnOnDespawnComponent>(target, out var spawn)
            || !ProtoMan.TryIndex(spawn.Prototype, out EntityPrototype? prototype)
            || !prototype.TryComp<ProjectileGrenadeComponent>(out _, EntityManager.ComponentFactory))
            return false;

        var ev = new TimedDespawnEvent();
        OnDespawn(target, spawn, ref ev);
        return true;
    }
}
