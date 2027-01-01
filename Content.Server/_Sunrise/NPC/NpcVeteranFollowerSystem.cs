using System.Numerics;
using Content.Server.NPC;
using Content.Server.NPC.HTN;
using Content.Server.NPC.Systems;
using Content.Shared._Sunrise.NPC;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Tag;
using Robust.Shared.Map;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._Sunrise.NPC;

public sealed partial class NpcVeteranFollowerSystem : EntitySystem
{
    private const float FastAcquireDelay = 5f;

    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private NPCSystem _npc = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private TagSystem _tag = default!;

    [Dependency] private EntityQuery<HTNComponent> _htnQuery = default!;
    [Dependency] private EntityQuery<TransformComponent> _xformQuery = default!;

    private static readonly TimeSpan UpdateCooldown = TimeSpan.FromSeconds(1);
    private TimeSpan _nextUpdate = TimeSpan.Zero;

    private readonly HashSet<Entity<MobStateComponent>> _nearbyMobs = [];

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<NpcVeteranFollowerComponent, MapInitEvent>(OnMapInit);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        if (_timing.CurTime < _nextUpdate)
            return;

        _nextUpdate = _timing.CurTime + UpdateCooldown;

        var query = EntityQueryEnumerator<NpcVeteranFollowerComponent, MobStateComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var comp, out var mobState, out var xform))
        {
            if (_tag.HasTag(uid, comp.BossTag) || !_mobState.IsAlive(uid, mobState))
                continue;

            comp.RecheckAccumulator -= (float) UpdateCooldown.TotalSeconds;
            if (comp.RecheckAccumulator > 0f)
                continue;

            comp.RecheckAccumulator = comp.RecheckCooldown;
            TryAssignFollowTarget(uid, comp, xform);
        }
    }

    private void OnMapInit(Entity<NpcVeteranFollowerComponent> ent, ref MapInitEvent args)
    {
        if (_tag.HasTag(ent, ent.Comp.BossTag) || !_mobState.IsAlive(ent))
            return;

        var xform = _xformQuery.GetComponent(ent);
        var foundTarget = TryAssignFollowTarget(ent, ent.Comp, xform);
        if (ent.Comp.RecheckCooldown <= 0f)
            return;

        var maxDelay = foundTarget
            ? ent.Comp.RecheckCooldown
            : MathF.Min(ent.Comp.RecheckCooldown, FastAcquireDelay);
        ent.Comp.RecheckAccumulator = _random.NextFloat() * maxDelay;
    }

    private bool TryAssignFollowTarget(EntityUid uid, NpcVeteranFollowerComponent comp, TransformComponent ownXform)
    {
        var ownCoords = _transform.GetMapCoordinates(uid, ownXform);
        var ownPos = ownCoords.Position;

        _nearbyMobs.Clear();
        _lookup.GetEntitiesInRange(ownCoords, comp.SearchRadius, _nearbyMobs);

        var isVeteran = _tag.HasTag(uid, comp.VeteranLeaderTag);

        EntityUid? closestVeteran = null;
        var closestVeteranDistance = float.MaxValue;
        EntityUid? closestBoss = null;
        var closestBossDistance = float.MaxValue;

        foreach (var candidate in _nearbyMobs)
        {
            var candidateUid = candidate.Owner;
            if (candidateUid == uid)
                continue;

            if (!_mobState.IsAlive(candidateUid, candidate.Comp))
                continue;

            var candidateCoords = _transform.GetMapCoordinates(candidateUid, _xformQuery.GetComponent(candidateUid));
            if (candidateCoords.MapId != ownCoords.MapId)
                continue;

            var distance = (candidateCoords.Position - ownPos).LengthSquared();
            if (_tag.HasTag(candidateUid, comp.BossTag))
            {
                if (distance >= closestBossDistance)
                    continue;

                closestBossDistance = distance;
                closestBoss = candidateUid;
                continue;
            }

            if (!isVeteran && _tag.HasTag(candidateUid, comp.VeteranLeaderTag))
            {
                if (distance >= closestVeteranDistance)
                    continue;

                closestVeteranDistance = distance;
                closestVeteran = candidateUid;
            }
        }

        var followTarget = isVeteran
            ? closestBoss
            : closestVeteran ?? closestBoss;

        if (followTarget == null)
        {
            ClearFollowTarget(uid);
            return false;
        }

        _npc.SetBlackboard(uid, NPCBlackboard.FollowTarget, new EntityCoordinates(followTarget.Value, Vector2.Zero));
        return true;
    }

    private void ClearFollowTarget(EntityUid uid)
    {
        if (!_htnQuery.TryGetComponent(uid, out var htn))
            return;

        htn.Blackboard.Remove<EntityCoordinates>(NPCBlackboard.FollowTarget);
    }
}
