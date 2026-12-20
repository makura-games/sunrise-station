using Content.Shared.Examine;
using Content.Shared.Weapons.Ranged.Systems;

namespace Content.Shared._Sunrise.FiringPins.Functionality;

public sealed partial class FiringPinShotCounterSystem : EntitySystem
{
    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<FiringPinShotCounterComponent, GunShotEvent>(OnGunShot);
        SubscribeLocalEvent<FiringPinShotCounterComponent, ExaminedEvent>(OnHolderExamined);
    }

    private void OnGunShot(Entity<FiringPinShotCounterComponent> ent, ref GunShotEvent args)
    {
        if (args.Ammo.Count == 0)
            return;

        ent.Comp.ShotsFired += args.Ammo.Count;
        Dirty(ent);
    }

    private void OnHolderExamined(Entity<FiringPinShotCounterComponent> ent, ref ExaminedEvent args)
    {
        if(!args.IsInDetailsRange) return;
        args.PushMarkup(Loc.GetString("firing-pin-shotcounter-shots-fired", ("shots", ent.Comp.ShotsFired)));
    }
}
