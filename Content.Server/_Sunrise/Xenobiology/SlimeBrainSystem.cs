using System.Diagnostics.CodeAnalysis;
using Content.Server.NPC.Pathfinding;
using Content.Shared._Sunrise.Xenobiology;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.FixedPoint;
using Content.Shared.Mobs.Components;
using Content.Shared.Tag;
using Robust.Shared.Map;
using Robust.Shared.GameObjects;

namespace Content.Server._Sunrise.Xenobiology;

/*
 * Slimes are a hive mind! Why? Because it's easier to program, there will only be one so we don't have to worry about a big update loop, and its hilarious.
 * This is going to be primarily event based and work with HTN, with the following design philosophy:
 * Slimes will each have Moods that determine their overall behavior. Moods inform the HTN as to which branch to take when deciding slime behavior.
 * For instance, calm slimes will slowly wander around and eat anything nearby tagged with Monkey, while hungry slimes will eat anything biological.
 * The slime hivemind holds memories. Memories are globally known dictionaries holding information relevant for slimes. Memories are shared by all slimes.
 * The most basic memory is opinion. Each entry is an EntityUid paired with a fixedpoint ranging from -100 to 100, with -100 being hatred and 100 being love.
 * Slimes, all slimes, will take orders from loved individuals and will KOS any hated individuals.
 * Opinion doesn't decay to any resting state. You make friends with slimes by feeding them and make enemies with slimes by attacking them or anyone they love.
 * Don't be surprised if shooting the Xenobiologist causes The Slime Swarm to brutalize you.
 * Memories dictate moods and their transitions. For instance, a slime will go from Calm to Hostile if there is an entity nearby with -50 opinion.
 * And more interestingly, a slime will enter go from Hungry to Search if commanded by someone with 100 opinion.
 * Slimes have poor situational awareness and will only switch their moods on an UpdateMood event, usually raised by HTN.
 * Because updating mood every tick sounds like a performance nightmare.
 */

public enum SlimeMood
{
    Calm,
    Desperate,
}

public sealed partial class SlimeBrainSystem : EntitySystem
{
    [Dependency] private IEntityManager _entManager = default!;
    [Dependency] private DamageableSystem _damageableSystem = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private PathfindingSystem _pathfinding = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    
    /// <summary>
    /// The set of food targets slimes can safely eat.
    /// </summary>
    private HashSet<EntityUid> TargetFood = new();

    /// <summary>
    /// The locations marked by slimes indicating there may be food nearby.
    /// Specifically, if a slime eats a monkey at a spot, they will mark it as a known food location.
    /// If a slime arrived to the spot and doesn't find any food to eat, they will un-mark it.
    /// </summary>
    private HashSet<EntityCoordinates> KnownFoodLocations = new();

    /// <summary>
    /// How far to look for food at each slime.
    /// </summary>
    public readonly float FoodSearchRange = 5F;
    
    /// <summary>
    /// The amount of damage below which the slime brain will consider the target to be edible.
    /// </summary>
    public readonly FixedPoint2 TargetDamageThreshold = 100;
    
    public bool IsEdibleBySlimeTest(EntityUid entity)
    {
        // Don't cannibalize other slimes
        if (_entManager.HasComponent<SlimeComponent>(entity)) return false;

        if (!_entManager.TryGetComponent<DamageableComponent>(entity, out var damage)) return false;
        
        if (!_entManager.HasComponent<MobStateComponent>(entity))
            return false;

        return _damageableSystem.GetTotalDamage((entity, damage)) < TargetDamageThreshold;
    }

    public bool TryAddTargetFood(EntityUid entity)
    {
        if (!IsEdibleBySlimeTest(entity))
            return false;

        TargetFood.Add(entity);
        return true;
    }

    public HashSet<EntityUid> AcquireTargetFoods()
    {
        TargetFood.RemoveWhere(possibleTarget => !IsEdibleBySlimeTest(possibleTarget));
        return new HashSet<EntityUid>(TargetFood);
    }

    /// <summary>
    /// Adds a given coordinate to the known feeding spots set.
    /// </summary>
    /// <param name="coordinates">The feeding spot location to add.</param>
    public void AddFeedingSpot(EntityCoordinates coordinates) => KnownFoodLocations.Add(coordinates);

    /// <summary>
    /// Retrieves the set of feeding spots known to the slime brain.
    /// </summary>
    /// <returns>The set of feeding spots.</returns>
    /// YES I KNOW THIS IS A CLONE OPERATION GET OFF MY BACK
    public HashSet<EntityCoordinates> AcquireFeedingSpots()
    {
        HashSet<EntityCoordinates> coordsToReturn = new();
        foreach (var coord in KnownFoodLocations)
        {
            coordsToReturn.Add(coord);
        }

        return coordsToReturn;
    }

    /// <summary>
    /// Called by slimes if they successfully eat food.
    /// </summary>
    /// <param name="entity">The slime entity.</param>
    public void SlimeSuccessfulEat(EntityUid entity)
    {
        if (_entManager.TryGetComponent<TransformComponent>(entity, out var transform))
            KnownFoodLocations.Add(transform.Coordinates);
    }

    /// <summary>
    /// Called by slimes if they couldn't find anything nearby to eat.
    /// </summary>
    /// <param name="entity">The slime entity.</param>
    public void SlimeUnsuccessfulFoodFind(EntityUid entity)
    {
        if (!_entManager.TryGetComponent<TransformComponent>(entity, out var transform))
            return;

        var currentCoordinates = transform.Coordinates;
        var currentMapCoordinates = currentCoordinates.ToMap(_entManager, _transform);
        var staleLocations = new List<EntityCoordinates>();

        foreach (var location in KnownFoodLocations)
        {
            if (location == currentCoordinates)
            {
                staleLocations.Add(location);
                continue;
            }

            var mapCoordinates = location.ToMap(_entManager, _transform);
            if (mapCoordinates.MapId != currentMapCoordinates.MapId)
                continue;

            if ((mapCoordinates.Position - currentMapCoordinates.Position).Length() <= FoodSearchRange)
                staleLocations.Add(location);
        }

        foreach (var location in staleLocations)
        {
            KnownFoodLocations.Remove(location);
        }
    }
}
