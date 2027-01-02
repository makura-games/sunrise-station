using Robust.Shared.GameStates;

namespace Content.Shared._Sunrise.Hands;

/// <summary>Запрещает владельцу призывать и использовать заклинания в руках.</summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class BlockHandSpellComponent : Component;
