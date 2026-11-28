using Content.Server.Doors.Systems;
using Content.Server.Power.EntitySystems;
using Content.Shared._Sunrise.ClockworkCult.Components;
using Content.Shared._Sunrise.Doors;
using Content.Shared._Sunrise.ClockworkCult.Systems;
using Content.Shared.Damage.Systems;
using Content.Shared.Popups;
using Content.Shared.Stunnable;
using Robust.Server.Audio;
using Robust.Shared.Timing;

namespace Content.Server._Sunrise.ClockworkCult.Structures;

/// <summary>
/// Server-side logic for clockwork pinion airlocks that allow cultists through
/// and shock unauthorized users with a cooldown to prevent stunlocking.
/// </summary>
public sealed partial class PinionDoorSystem : SharedPinionDoorSystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private DoorSystem _doorSystem = default!;
    [Dependency] private PowerReceiverSystem _powerReceiver = default!;
    [Dependency] private DamageableSystem _damageable = default!;
    [Dependency] private SharedStunSystem _stun = default!;
    [Dependency] private AudioSystem _audio = default!;
    [Dependency] private SharedPopupSystem _popup = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<PinionDoorComponent, DoorOperationDeniedEvent>(OnOperationDenied);
    }

    private void OnOperationDenied(Entity<PinionDoorComponent> ent, ref DoorOperationDeniedEvent args)
    {
        Process(ent, args.User);
    }

    /// <summary>
    /// Checks whether the user may operate the pinion airlock; shocks and denies non-cultists if powered and off cooldown.
    /// </summary>
    public bool Process(Entity<PinionDoorComponent> ent, EntityUid user)
    {
        if (IsClockworkMember(user))
            return true;

        if (!_powerReceiver.IsPowered(ent.Owner))
            return false;

        var curTime = _timing.CurTime;
        if (curTime < ent.Comp.NextShockTime)
            return false;

        ent.Comp.NextShockTime = curTime + ent.Comp.ShockCooldown;

        _doorSystem.Deny(ent.Owner);

        _damageable.TryChangeDamage(user, ent.Comp.ShockDamage, origin: ent.Owner);
        _stun.TryAddParalyzeDuration(user, TimeSpan.FromSeconds(ent.Comp.ParalyzeTime));

        if (ent.Comp.ShockSound != null)
            _audio.PlayPvs(ent.Comp.ShockSound, ent.Owner);

        _popup.PopupEntity(Loc.GetString("clockwork-pinion-door-shocked"), ent.Owner, user, PopupType.MediumCaution);

        return false;
    }
}
