using Content.Shared._Sunrise.ClockworkCult.Arsenal.Components;
using Content.Shared._Sunrise.ClockworkCult.Components;
using Content.Shared._Sunrise.Throwing.Components;
using Content.Shared.Popups;
using Content.Shared.Throwing;
using Content.Shared.Humanoid;
using Content.Shared.Random.Helpers;
using Content.Shared.Weapons.Melee.Events;

namespace Content.Shared._Sunrise.ClockworkCult.Arsenal;

public sealed partial class ClockworkArsenalSystem
{
    private void InitializeSpear()
    {
        SubscribeLocalEvent<ClockworkThrownWeaponComponent, ThrowDoHitEvent>(OnThrownWeaponDoHit,
            before: [typeof(Content.Shared.Projectiles.SharedProjectileSystem)]);
    }

    private void OnThrownWeaponDoHit(Entity<ClockworkThrownWeaponComponent> weapon, ref ThrowDoHitEvent args)
    {
        if (_embedQuery.HasComp(weapon.Owner) &&
            (!HasComp<HumanoidProfileComponent>(args.Target) ||
             _cultistQuery.HasComp(args.Target) ||
             (TryComp<ClockworkSpearComponent>(weapon.Owner, out var spear) &&
              !SharedRandomExtensions.PredictedProb(_timing,
                  Math.Clamp(spear.EmbedChance, 0f, 1f),
                  GetNetEntity(weapon.Owner),
                  GetNetEntity(args.Target)))))
            args = args with { PreventEmbedding = true };

        // Союзника обрабатывает общий перехват; остальных сохраняем на физической траектории отскока.
        if ((!_cultistQuery.HasComp(args.Target) || args.Target == args.Component.Thrower) &&
            TryComp<SunriseThrownItemDamageComponent>(weapon.Owner, out var thrownDamage) &&
            thrownDamage.UsePhysicsBounce && _thrownItemQuery.HasComp(weapon.Owner))
            _thrown.StopThrow(weapon.Owner, args.Component);
    }
}
