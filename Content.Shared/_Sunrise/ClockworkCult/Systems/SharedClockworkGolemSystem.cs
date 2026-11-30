using Content.Shared._Sunrise.ClockworkCult.Components;
using Content.Shared.Weapons.Ranged.Events;

namespace Content.Shared._Sunrise.ClockworkCult.Systems;

/// <summary>Ограничивает использование огнестрельного оружия латунным големом.</summary>
public sealed class SharedClockworkGolemSystem : EntitySystem
{
    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<ClockworkGolemComponent, ShotAttemptedEvent>(OnShotAttempted);
    }

    private void OnShotAttempted(Entity<ClockworkGolemComponent> ent, ref ShotAttemptedEvent args)
    {
        args.Cancel();
    }
}
