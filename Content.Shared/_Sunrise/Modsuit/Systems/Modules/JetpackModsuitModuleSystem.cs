using Content.Shared._Sunrise.Modsuit.Components.Modules;
using Content.Shared.Gravity;
using Content.Shared.Movement.Components;
using Content.Shared.Movement.Events;
using Content.Shared.Movement.Systems;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Systems;

namespace Content.Shared._Sunrise.Modsuit.Systems.Modules;

/// <summary>
/// Разгоняет владельца костюма в невесомости. Там, где есть гравитация, включённый джетпак просто ждёт.
/// </summary>
public sealed partial class JetpackModsuitModuleSystem : EntitySystem
{
    [Dependency] private MovementSpeedModifierSystem _movementSpeed = default!;
    [Dependency] private SharedGravitySystem _gravity = default!;
    [Dependency] private SharedModsuitSystem _modsuit = default!;
    [Dependency] private SharedPhysicsSystem _physics = default!;

    [Dependency] private EntityQuery<JetpackModsuitModuleComponent> _moduleQuery;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<JetpackModsuitModuleComponent, ModsuitModuleEnabledEvent>(OnEnabled);
        SubscribeLocalEvent<JetpackModsuitModuleComponent, ModsuitModuleDisabledEvent>(OnDisabled);
        SubscribeLocalEvent<ModsuitJetpackUserComponent, WeightlessnessChangedEvent>(OnWeightlessnessChanged);
        SubscribeLocalEvent<ModsuitJetpackUserComponent, RefreshWeightlessModifiersEvent>(OnRefreshWeightlessModifiers);
        SubscribeLocalEvent<ModsuitJetpackUserComponent, CanWeightlessMoveEvent>(OnCanWeightlessMove);
    }

    private void OnEnabled(Entity<JetpackModsuitModuleComponent> ent, ref ModsuitModuleEnabledEvent args)
    {
        var user = EnsureComp<ModsuitJetpackUserComponent>(args.Wearer);
        user.Module = ent;
        Dirty(args.Wearer, user);

        SetThrust(args.Wearer, args.Modsuit, _gravity.IsWeightless(args.Wearer));
    }

    private void OnDisabled(Entity<JetpackModsuitModuleComponent> ent, ref ModsuitModuleDisabledEvent args)
    {
        RemComp<ModsuitJetpackUserComponent>(args.Wearer);
        SetThrust(args.Wearer, args.Modsuit, false);
    }

    private void OnWeightlessnessChanged(Entity<ModsuitJetpackUserComponent> ent, ref WeightlessnessChangedEvent args)
    {
        if (_modsuit.TryGetModsuit(ent.Comp.Module, out var modsuit))
            SetThrust(ent, modsuit.Value, args.Weightless);
    }

    private void OnRefreshWeightlessModifiers(Entity<ModsuitJetpackUserComponent> ent, ref RefreshWeightlessModifiersEvent args)
    {
        if (!_moduleQuery.TryComp(ent.Comp.Module, out var module))
            return;

        args.WeightlessAcceleration = module.Acceleration;
        args.WeightlessModifier = module.SpeedModifier;
        args.WeightlessFriction = module.Friction;
        args.WeightlessFrictionNoInput = module.Friction;
    }

    private void OnCanWeightlessMove(Entity<ModsuitJetpackUserComponent> ent, ref CanWeightlessMoveEvent args)
    {
        args.CanMove = true;
    }

    private void SetThrust(EntityUid user, EntityUid modsuit, bool enabled)
    {
        if (TryComp<PhysicsComponent>(user, out var physics))
            _physics.SetBodyStatus(user, physics, enabled ? BodyStatus.InAir : BodyStatus.OnGround);

        // По этому компоненту клиент рисует след из сопел.
        if (enabled)
            EnsureComp<ActiveJetpackComponent>(modsuit);
        else
            RemComp<ActiveJetpackComponent>(modsuit);

        _movementSpeed.RefreshWeightlessModifiers(user);
    }
}
