using Content.Server.Atmos.EntitySystems;

namespace Content.Server._Sunrise.Atmos.Components;

/// <summary>
/// Маркер сущности с активным горением, намоканием или тушением для обработки в <see cref="FlammableSystem"/>.
/// </summary>
[RegisterComponent]
[Access(typeof(FlammableSystem))]
public sealed partial class ActiveFlammableComponent : Component;
