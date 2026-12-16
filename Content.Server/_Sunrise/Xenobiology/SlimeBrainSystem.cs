using Content.Shared.Bed.Sleep;
using Content.Shared.Body.Systems;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Inventory;
using Content.Shared.Movement.Pulling.Components;
using Content.Shared.Movement.Pulling.Systems;
using Content.Shared.StatusEffectNew;
using Content.Shared.Storage;
using Robust.Shared.Random;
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
    private static readonly ReagentId HaloperidolReagent = new("Haloperidol", null);

    [Dependency] private SlimeSystem _slimes = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private PullingSystem _pull = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private BloodstreamSystem _blood = default!;
    [Dependency] private StatusEffectsSystem _status = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private Robust.Shared.Containers.SharedContainerSystem _containers = default!;
    [Dependency] private IEntityManager _entManager = default!;
    [Dependency] private DamageableSystem _damageableSystem = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private PathfindingSystem _pathfinding = default!;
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
        
        if (!_entManager.TryGetComponent<MobStateComponent>(entity, out var state) ||
            state.CurrentState == Content.Shared.Mobs.MobState.Dead ||
            _containers.IsEntityOrParentInContainer(entity))
            return false;

        return _damageableSystem.GetTotalDamage((entity, damage)) < TargetDamageThreshold;
    }

    public bool CanFeed(EntityUid owner, EntityUid target) =>
        IsEdibleBySlimeTest(target) &&
        _interaction.InRangeUnobstructed(owner, target, range: SlimeSystem.EatRange);

    public bool TryFeed(Entity<SlimeComponent> slime, EntityUid target)
    {
        if (!CanFeed(slime, target) || !TryComp<PullableComponent>(target, out var victim))
            return false;

        var attaching = victim.Puller != slime.Owner;
        if (attaching && (victim.BeingPulled || !_pull.TryStartPull(slime.Owner, target)))
            return false;

        if (!_slimes.TryEat(slime.AsNullable(), target))
            return false;

        SlimeSuccessfulEat(slime.Owner);
        var dose = new Solution();
        dose.AddReagent(HaloperidolReagent, 1);
        _blood.TryAddToBloodstream(target, dose);
        if (attaching)
        {
            _status.TryAddStatusEffectDuration(target, SleepingSystem.StatusEffectForcedSleeping, TimeSpan.FromSeconds(4));
            if (_random.Prob(0.1f))
                DissolveItem(target);
        }

        return true;
    }

    public void Release(EntityUid owner, EntityUid target)
    {
        if (TryComp<PullableComponent>(target, out var victim) && victim.Puller == owner)
            _pull.TryStopPull(target, victim, owner);
    }

    private void DissolveItem(EntityUid target)
    {
        var items = new List<EntityUid>();
        if (HasComp<InventoryComponent>(target))
        {
            var slots = _inventory.GetSlotEnumerator(target);
            while (slots.NextItem(out var item, out _))
            {
                items.Add(item);
                if (TryComp<StorageComponent>(item, out var storage))
                    items.AddRange(storage.StoredItems.Keys);
            }
        }

        if (HasComp<Content.Shared.Hands.Components.HandsComponent>(target))
            items.AddRange(_hands.EnumerateHeld(target));

        if (items.Count == 0)
            return;

        var selected = items[_random.Next(items.Count)];
        if (TryComp<StorageComponent>(selected, out var bag))
        {
            foreach (var content in new List<EntityUid>(bag.StoredItems.Keys))
                _containers.Remove(content, bag.Container);
        }

        QueueDel(selected);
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

        KnownFoodLocations.Remove(transform.Coordinates);
    }
}
