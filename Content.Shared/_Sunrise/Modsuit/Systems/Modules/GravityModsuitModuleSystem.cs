using Content.Shared._Sunrise.Modsuit.Components.Modules;
using Content.Shared.Alert;
using Content.Shared.Atmos.Components;
using Content.Shared.Gravity;
using Content.Shared.Movement.Systems;
using Content.Shared.Standing;

namespace Content.Shared._Sunrise.Modsuit.Systems.Modules;

/// <summary>
/// Управляет весом владельца костюма: магнитная подошва держит его на полу, антигравитация поднимает над ним.
/// </summary>
public sealed partial class GravityModsuitModuleSystem : EntitySystem
{
    [Dependency] private AlertsSystem _alerts = default!;
    [Dependency] private MovementSpeedModifierSystem _movementSpeed = default!;
    [Dependency] private SharedGravitySystem _gravity = default!;
    [Dependency] private StandingStateSystem _standing = default!;

    [Dependency] private EntityQuery<MovedByPressureComponent> _pressureQuery;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<GravityModsuitModuleComponent, ModsuitModuleEnabledEvent>(OnEnabled);
        SubscribeLocalEvent<GravityModsuitModuleComponent, ModsuitModuleDisabledEvent>(OnDisabled);
        SubscribeLocalEvent<GravityModsuitModuleComponent, ModsuitModuleRelayedEvent<IsWeightlessEvent>>(OnIsWeightless);
        SubscribeLocalEvent<GravityModsuitModuleComponent, ModsuitModuleRelayedEvent<RefreshMovementSpeedModifiersEvent>>(OnRefreshSpeed);
    }

    private void OnEnabled(Entity<GravityModsuitModuleComponent> ent, ref ModsuitModuleEnabledEvent args)
    {
        Refresh(ent, args.Wearer, true);
    }

    private void OnDisabled(Entity<GravityModsuitModuleComponent> ent, ref ModsuitModuleDisabledEvent args)
    {
        Refresh(ent, args.Wearer, false);
    }

    private void OnIsWeightless(Entity<GravityModsuitModuleComponent> ent, ref ModsuitModuleRelayedEvent<IsWeightlessEvent> args)
    {
        if (args.Args.Handled || args.Modsuit.Comp.Wearer is not { } wearer)
            return;

        // Парить лёжа нельзя, а магнитам нужен пол под ногами.
        if (ent.Comp.Weightless ? _standing.IsDown(wearer) : !_gravity.EntityOnGravitySupportingGridOrMap(wearer))
            return;

        args.Args.IsWeightless = ent.Comp.Weightless;
        args.Args.Handled = true;
    }

    private void OnRefreshSpeed(Entity<GravityModsuitModuleComponent> ent, ref ModsuitModuleRelayedEvent<RefreshMovementSpeedModifiersEvent> args)
    {
        args.Args.ModifySpeed(ent.Comp.SpeedModifier);
    }

    private void Refresh(Entity<GravityModsuitModuleComponent> ent, EntityUid wearer, bool enabled)
    {
        if (!ent.Comp.Weightless && _pressureQuery.TryComp(wearer, out var pressure))
            pressure.Enabled = !enabled;

        _gravity.RefreshWeightless(wearer);
        _movementSpeed.RefreshMovementSpeedModifiers(wearer);

        if (ent.Comp.Alert is not { } alert)
            return;

        if (enabled)
            _alerts.ShowAlert(wearer, alert);
        else
            _alerts.ClearAlert(wearer, alert);
    }
}
