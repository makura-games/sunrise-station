using Content.Shared.Shuttles.BUIStates;
using Robust.Shared.Map;
using Robust.Shared.Serialization;

namespace Content.Shared._Starlight.Weapons.Gunnery;

/// <summary>
/// Full BUI state sent from server to client for the gunnery console.
/// Wraps the standard <see cref="NavInterfaceState"/> radar data and adds
/// a list of cannon positions and guided-projectile tracking.
/// </summary>
[Serializable, NetSerializable]
public sealed class GunneryConsoleBoundUserInterfaceState : BoundUserInterfaceState
{
    /// <summary>Standard radar state (grids, docks, blips, laser traces).</summary>
    public readonly NavInterfaceState NavState;

    /// <summary>
    /// Positions and identities of all shuttle-mounted cannons on this grid
    /// that are visible to this console.
    /// </summary>
    public readonly List<CannonBlipData> Cannons;

    /// <summary>
    /// Network entity of the guided projectile currently being tracked by this
    /// console, or <c>null</c> if no guidance is active.
    /// </summary>
    public readonly NetEntity? TrackedGuidedProjectile;
    public readonly bool HasServer; // Sunrise added - состояние сервера управления огнём

    public GunneryConsoleBoundUserInterfaceState(
        NavInterfaceState navState,
        List<CannonBlipData> cannons,
        NetEntity? trackedGuidedProjectile,
        bool hasServer) // Sunrise edit - состояние сервера управления огнём
    {
        NavState       = navState;
        Cannons        = cannons;
        TrackedGuidedProjectile = trackedGuidedProjectile;
        HasServer = hasServer; // Sunrise added - состояние сервера управления огнём
    }
}

/// <summary>
/// Represents a shuttle-mounted cannon on the gunnery radar.
/// </summary>
[Serializable, NetSerializable]
public readonly struct CannonBlipData
{
    /// <summary>Entity-space coordinates of the cannon (same grid as the console).</summary>
    public readonly NetCoordinates Coordinates;

    /// <summary>Network entity identifier — sent back in fire messages.</summary>
    public readonly NetEntity Entity;

    /// <summary>Display name shown in the cannon list.</summary>
    public readonly string Name;

    /// <summary>Remaining cooldown in seconds; 0 when the cannon is ready to fire.</summary>
    public readonly float CooldownSeconds;

    public readonly bool HasAmmo; // Sunrise added - отображение боезапаса
    public readonly GunneryCategory Category; // Sunrise added - фильтр вооружения

    public CannonBlipData(NetCoordinates coordinates, NetEntity entity, string name, float cooldownSeconds = 0f, bool hasAmmo = true, GunneryCategory category = GunneryCategory.Unknown) // Sunrise edit - данные вооружения
    {
        Coordinates     = coordinates;
        Entity          = entity;
        Name            = name;
        CooldownSeconds = cooldownSeconds;
        HasAmmo         = hasAmmo; // Sunrise added - отображение боезапаса
        Category        = category; // Sunrise added - фильтр вооружения
    }
}
