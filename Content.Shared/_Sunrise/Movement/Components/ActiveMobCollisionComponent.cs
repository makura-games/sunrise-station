using Content.Shared.Movement.Systems;

namespace Content.Shared._Sunrise.Movement.Components;

/// <summary>
/// Маркер сущности в активном столкновении мобов для тика <see cref="SharedMobCollisionSystem"/>.
/// </summary>
[RegisterComponent]
[Access(typeof(SharedMobCollisionSystem))]
public sealed partial class ActiveMobCollisionComponent : Component;
