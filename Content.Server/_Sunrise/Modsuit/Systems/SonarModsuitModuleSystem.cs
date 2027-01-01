using Content.Shared._Sunrise.Modsuit;
using Content.Shared._Sunrise.Modsuit.Components.Modules;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Popups;
using Robust.Server.Audio;
using Robust.Shared.Map;

namespace Content.Server._Sunrise.Modsuit.Systems;

/// <summary>
/// Ищет живых существ вокруг владельца костюма и отправляет их положение только ему.
/// </summary>
public sealed partial class SonarModsuitModuleSystem : EntitySystem
{
    [Dependency] private AudioSystem _audio = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    private readonly HashSet<Entity<MobStateComponent>> _mobs = new();

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<SonarModsuitModuleComponent, ModsuitModuleUsedEvent>(OnUsed);
    }

    private void OnUsed(Entity<SonarModsuitModuleComponent> ent, ref ModsuitModuleUsedEvent args)
    {
        args.Handled = true;
        _audio.PlayPvs(ent.Comp.Sound, args.Wearer);

        _mobs.Clear();
        _lookup.GetEntitiesInRange(Transform(args.Wearer).Coordinates, ent.Comp.Range, _mobs);

        var targets = new List<NetCoordinates>();

        foreach (var mob in _mobs)
        {
            if (mob.Owner != args.Wearer && !_mobState.IsDead(mob, mob.Comp))
                targets.Add(GetNetCoordinates(_transform.GetMoverCoordinates(mob)));
        }

        _popup.PopupEntity(Loc.GetString("modsuit-sonar-result", ("count", targets.Count)), args.Wearer, args.Wearer);

        if (targets.Count > 0)
            RaiseNetworkEvent(new ModsuitSonarPingEvent(GetNetEntity(ent), targets), args.Wearer);
    }
}
