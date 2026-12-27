using Content.Server.Explosion.Components;
using Content.Shared.Trigger.Systems;

#pragma warning disable IDE0130
namespace Content.Server.Explosion.EntitySystems;

public sealed partial class ProjectileGrenadeSystem
{
    /* Срабатывание штатной начинки снаряда при перехвате. */
    [Dependency] private TriggerSystem _pointDefenseTrigger = default!;

    /// <summary>Запускает штатный триггер осколочной начинки, если она есть.</summary>
    public bool TryTriggerOnIntercept(EntityUid target, EntityUid user)
    {
        if (!TryComp<ProjectileGrenadeComponent>(target, out var grenade))
            return false;

        _pointDefenseTrigger.Trigger(target, user, grenade.TriggerKey, predicted: false);
        return true;
    }
}
