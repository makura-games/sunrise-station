using Content.Server.Popups;
using Content.Shared.Pinpointer;
using Content.Shared.Verbs;
using Robust.Shared.Map;
using Robust.Shared.Random;
using Robust.Shared.Utility;

// ReSharper disable once CheckNamespace
namespace Content.Server.Pinpointer;

public sealed partial class PinpointerSystem
{
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private PopupSystem _popups = default!;
    [Dependency] private EntityQuery<TransformComponent> _xformQuery = default!;

    private void InitializeSunrise()
    {
        SubscribeLocalEvent<PinpointerComponent, GetVerbsEvent<AlternativeVerb>>(AddSwitchVerb);
    }

    public void PointAt(Entity<PinpointerComponent> ent, EntityUid? target, EntityCoordinates? coordinates = null, string? name = null)
    {
        ent.Comp.CoordinateTarget = coordinates;
        SetTarget(ent.AsNullable(), target);
        if (target == null)
            SetTargetName(ent.AsNullable(), name);
        SetActive(ent.AsNullable(), target != null || coordinates != null);
        UpdateDirectionToTarget(ent.AsNullable());
        UpdateAppearance(ent.AsNullable());
    }

    private bool TryUpdateCoordinateTarget(Entity<PinpointerComponent> ent)
    {
        if (ent.Comp.CoordinateTarget is not { } target)
            return false;

        var distance = Distance.Unknown;
        if (target.IsValid(EntityManager))
        {
            var destination = _transform.ToMapCoordinates(target);
            var source = _transform.GetMapCoordinates(ent.Owner);
            if (source.MapId != MapId.Nullspace && source.MapId == destination.MapId)
            {
                var direction = destination.Position - source.Position;
                TrySetArrowAngle(ent.AsNullable(), direction.ToWorldAngle());
                distance = CalculateDistance(direction, ent.Comp);
            }
        }
        var oldDistance = ent.Comp.DistanceToTarget;
        SetDistance(ent.AsNullable(), distance);
        if (oldDistance != ent.Comp.DistanceToTarget)
            UpdateAppearance(ent.AsNullable());
        return true;
    }

    private void AddSwitchVerb(Entity<PinpointerComponent> ent, ref GetVerbsEvent<AlternativeVerb> args)
    {
        if (!args.CanInteract || !args.CanAccess || ent.Comp.Component == null)
            return;

        var user = args.User;
        args.Verbs.Add(new AlternativeVerb
        {
            Act = () => SwitchTarget(ent, user),
            Text = Loc.GetString("pinpointer-switch-target"),
            Priority = 2,
        });
    }

    private void SwitchTarget(Entity<PinpointerComponent> ent, EntityUid user)
    {
        if (ent.Comp.IsActive && ent.Comp.Component != null)
        {
            if (!EntityManager.ComponentFactory.TryGetRegistration(ent.Comp.Component, out var registration))
            {
                Log.Error($"Unable to find component registration for {ent.Comp.Component} for pinpointer!");
                DebugTools.Assert(false);
                return;
            }

            var target = FindNextSunriseTargetFromComponent(ent.Owner, registration.Type, ent.Comp.Target);
            ent.Comp.CoordinateTarget = null;
            SetTarget(ent.AsNullable(), target);
        }

        _popups.PopupEntity(Loc.GetString("pinpointer-target-switched"), user, user);
    }

    private EntityUid? FindNextSunriseTargetFromComponent(
        Entity<TransformComponent?> ent,
        Type componentType,
        EntityUid? currentTarget)
    {
        if (!Resolve(ent, ref ent.Comp))
            return null;

        var mapId = ent.Comp.MapID;
        List<EntityUid> targets = [];

        foreach (var (otherUid, _) in EntityManager.GetAllComponents(componentType))
        {
            if (!_xformQuery.TryGetComponent(otherUid, out var otherTransform) || otherTransform.MapID != mapId)
                continue;

            targets.Add(otherUid);
        }

        if (targets.Count > 1 && currentTarget is { } current)
            targets.Remove(current);

        return targets.Count > 0 ? _random.Pick(targets) : null;
    }
}
