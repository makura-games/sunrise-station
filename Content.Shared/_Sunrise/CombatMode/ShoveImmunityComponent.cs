using Robust.Shared.GameStates;

namespace Content.Shared._Sunrise.CombatMode;

/// <summary>
/// Сущность с этим компонентом нельзя толкнуть или обезоружить.
/// </summary>
[RegisterComponent, NetworkedComponent]
[Access(typeof(ShoveImmunitySystem))]
public sealed partial class ShoveImmunityComponent : Component;
