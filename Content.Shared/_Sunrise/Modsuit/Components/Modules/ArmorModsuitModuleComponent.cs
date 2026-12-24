using Content.Shared._Sunrise.Modsuit.Systems.Modules;
using Content.Shared.Damage;
using Robust.Shared.GameStates;

namespace Content.Shared._Sunrise.Modsuit.Components.Modules;

/// <summary>
/// Модуль, который снижает урон владельца, пока работает.
/// </summary>
[RegisterComponent, NetworkedComponent]
[Access(typeof(ArmorModsuitModuleSystem))]
public sealed partial class ArmorModsuitModuleComponent : Component
{
    /// <summary>
    /// Модификаторы входящего урона.
    /// </summary>
    [DataField(required: true)]
    public DamageModifierSet Modifiers = default!;
}
