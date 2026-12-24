using Content.Shared._Sunrise.Modsuit.Components;
using Content.Shared._Sunrise.Modsuit.Components.Modules;
using Content.Shared.Damage.Systems;
using Content.Shared.Weapons.Melee.Events;
using Content.Shared.Weapons.Ranged.Events;

namespace Content.Shared._Sunrise.Modsuit.Systems.Modules;

/// <summary>
/// Прерывает работу модуля боем: так маскировка спадает от удара или выстрела.
/// </summary>
public sealed partial class InterruptModsuitModuleSystem : EntitySystem
{
    [Dependency] private SharedModsuitSystem _modsuit = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<InterruptModsuitModuleComponent, ModsuitModuleRelayedEvent<AttackedEvent>>(OnAttacked);
        SubscribeLocalEvent<InterruptModsuitModuleComponent, ModsuitModuleRelayedEvent<MeleeAttackEvent>>(OnMeleeAttack);
        SubscribeLocalEvent<InterruptModsuitModuleComponent, ModsuitModuleRelayedEvent<SelfBeforeGunShotEvent>>(OnGunShot);
        SubscribeLocalEvent<InterruptModsuitModuleComponent, ModsuitModuleRelayedEvent<DamageModifyEvent>>(OnDamageModify);
    }

    private void OnAttacked(Entity<InterruptModsuitModuleComponent> ent, ref ModsuitModuleRelayedEvent<AttackedEvent> args)
    {
        Interrupt(ent);
    }

    private void OnMeleeAttack(Entity<InterruptModsuitModuleComponent> ent, ref ModsuitModuleRelayedEvent<MeleeAttackEvent> args)
    {
        Interrupt(ent);
    }

    private void OnGunShot(Entity<InterruptModsuitModuleComponent> ent, ref ModsuitModuleRelayedEvent<SelfBeforeGunShotEvent> args)
    {
        Interrupt(ent);
    }

    private void OnDamageModify(Entity<InterruptModsuitModuleComponent> ent, ref ModsuitModuleRelayedEvent<DamageModifyEvent> args)
    {
        if (args.Args.Origin != null && args.Args.Damage.AnyPositive())
            Interrupt(ent);
    }

    private void Interrupt(EntityUid module)
    {
        if (!TryComp<ModsuitModuleComponent>(module, out var comp) || !comp.Enabled)
            return;

        _modsuit.DisableModule((module, comp));
        _modsuit.StartCooldown((module, comp));
    }
}
