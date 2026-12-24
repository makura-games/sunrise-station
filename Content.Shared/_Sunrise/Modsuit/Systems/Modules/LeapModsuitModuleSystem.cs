using Content.Shared._Sunrise.Modsuit.Components.Modules;
using Content.Shared.Gravity;
using Content.Shared.Standing;
using Content.Shared.Throwing;
using Robust.Shared.Audio.Systems;

namespace Content.Shared._Sunrise.Modsuit.Systems.Modules;

/// <summary>
/// Прыжок владельца костюма на реактивной тяге туда, куда он смотрит.
/// </summary>
public sealed partial class LeapModsuitModuleSystem : EntitySystem
{
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedGravitySystem _gravity = default!;
    [Dependency] private StandingStateSystem _standing = default!;
    [Dependency] private ThrowingSystem _throwing = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<LeapModsuitModuleComponent, ModsuitModuleUseAttemptEvent>(OnUseAttempt);
        SubscribeLocalEvent<LeapModsuitModuleComponent, ModsuitModuleUsedEvent>(OnUsed);
    }

    private void OnUseAttempt(Entity<LeapModsuitModuleComponent> ent, ref ModsuitModuleUseAttemptEvent args)
    {
        if (!_gravity.IsWeightless(args.Wearer) && !_standing.IsDown(args.Wearer))
            return;

        args.Cancelled = true;
        args.Reason = "modsuit-leap-no-footing";
    }

    private void OnUsed(Entity<LeapModsuitModuleComponent> ent, ref ModsuitModuleUsedEvent args)
    {
        var xform = Transform(args.Wearer);
        var target = xform.Coordinates.Offset(xform.LocalRotation.ToWorldVec() * ent.Comp.Distance);

        _throwing.TryThrow(args.Wearer, target, ent.Comp.Speed);
        _audio.PlayPredicted(ent.Comp.Sound, args.Wearer, args.Wearer);
        args.Handled = true;
    }
}
