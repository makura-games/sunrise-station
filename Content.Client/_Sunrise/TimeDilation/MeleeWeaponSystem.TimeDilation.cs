using Content.Shared._Sunrise.TimeDilation;

namespace Content.Client.Weapons.Melee;

public sealed partial class MeleeWeaponSystem
{
    private float GetSwingSpeed(EntityUid user) =>
        TryComp<TimeDilationComponent>(user, out var clock) && !clock.ClientExpired ? clock.MeleeAttackRate : 1f;

    private void ApplySwingSpeed(EntityUid animation, float speed)
    {
        if (speed >= 1f)
            return;

        // Дуга создаётся только на клиенте и наследует скорость удара в момент взмаха.
        EnsureComp<TimeDilationComponent>(animation).TimerSpeed = speed;
    }
}
