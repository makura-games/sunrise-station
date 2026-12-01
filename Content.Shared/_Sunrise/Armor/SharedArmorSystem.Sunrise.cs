using Content.Shared.Damage;

// ReSharper disable once CheckNamespace
namespace Content.Shared.Armor;

public abstract partial class SharedArmorSystem
{
    /// <summary>
    /// Заменяет набор модификаторов брони сущности.
    /// </summary>
    public void SetModifiers(Entity<ArmorComponent?> ent, DamageModifierSet modifiers)
    {
        if (!Resolve(ent, ref ent.Comp))
            return;

        ent.Comp.Modifiers = modifiers;
    }
}
