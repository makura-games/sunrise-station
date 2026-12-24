using Content.Shared._Sunrise.Modsuit.Components.Modules;
using Content.Shared.Damage;
using Content.Shared.Damage.Systems;

namespace Content.Shared._Sunrise.Modsuit.Systems.Modules;

/// <summary>
/// Применяет к урону владельца модификаторы защитных модулей.
/// </summary>
public sealed partial class ArmorModsuitModuleSystem : EntitySystem
{
    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<ArmorModsuitModuleComponent, ModsuitModuleRelayedEvent<DamageModifyEvent>>(OnDamageModify);
    }

    private void OnDamageModify(Entity<ArmorModsuitModuleComponent> ent, ref ModsuitModuleRelayedEvent<DamageModifyEvent> args)
    {
        args.Args.Damage = DamageSpecifier.ApplyModifierSet(args.Args.Damage, ent.Comp.Modifiers);
    }
}
