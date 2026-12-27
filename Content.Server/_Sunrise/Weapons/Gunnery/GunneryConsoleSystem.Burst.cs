using Content.Shared._Starlight.Weapons.Gunnery;
using Content.Shared.Weapons.Ranged.Components;
using Robust.Shared.Map;

#pragma warning disable IDE0130
namespace Content.Server._Starlight.Weapons.Gunnery;

public sealed partial class GunneryConsoleSystem
{
    /* Завершение уже начатого залпа независимо от удержания кнопки. */
    private readonly Dictionary<EntityUid, (EntityUid Console, EntityCoordinates Target)> _sunriseBursts = new();
    private readonly List<EntityUid> _sunriseCompletedBursts = new();

    private void TrackSunriseBurst(EntityUid console, EntityUid cannon, GunComponent gun, EntityCoordinates target)
    {
        if (gun.BurstActivated)
            _sunriseBursts.TryAdd(cannon, (console, target));
    }

    private void UpdateSunriseBursts()
    {
        _sunriseCompletedBursts.Clear();
        foreach (var (cannon, pending) in _sunriseBursts)
        {
            if (!TryComp<GunneryConsoleComponent>(pending.Console, out var console)
                || !TryValidateFireRequest(pending.Console, console, cannon, pending.Target, out var gun)
                || !gun.BurstActivated)
            {
                _sunriseCompletedBursts.Add(cannon);
                continue;
            }

            TryFireCannon(pending.Console, console, cannon, gun, pending.Target);
            if (!gun.BurstActivated)
                _sunriseCompletedBursts.Add(cannon);
        }

        foreach (var cannon in _sunriseCompletedBursts)
            _sunriseBursts.Remove(cannon);
    }
}
