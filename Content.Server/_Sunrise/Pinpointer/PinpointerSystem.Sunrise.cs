using System.Diagnostics.CodeAnalysis;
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

    /// <summary>Включает указатель на сущность или точку. Без цели выключает его.</summary>
    public void PointAt(Entity<PinpointerComponent> ent, EntityUid? target, EntityCoordinates? coordinates = null, string? name = null)
    {
        var pointer = ent.AsNullable();
        SetTarget(pointer, target);
        if (target == null && coordinates is { } point)
            SetCoordinateTarget(ent.Comp, point, name);

        var active = target != null || coordinates != null;
        SetActive(pointer, active);
        if (active)
            UpdateDirectionToTarget(pointer);
        else
            SetDistance(pointer, Distance.Unknown);

        UpdateAppearance(pointer);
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
        if (!args.CanInteract || !args.CanAccess || !CanSwitchTarget(ent.Comp, out _))
            return;

        var user = args.User;
        args.Verbs.Add(new AlternativeVerb
        {
            Act = () => TrySwitchTarget(ent, user),
            Text = Loc.GetString("pinpointer-switch-target"),
            Priority = 2,
        });
    }

    private static bool CanSwitchTarget(PinpointerComponent pointer, [NotNullWhen(true)] out string? component)
    {
        component = pointer.Component;
        return pointer.IsActive && component != null;
    }

    private void TrySwitchTarget(Entity<PinpointerComponent> ent, EntityUid user)
    {
        if (!CanSwitchTarget(ent.Comp, out var component))
            return;

        if (!EntityManager.ComponentFactory.TryGetRegistration(component, out var registration))
        {
            Log.Error($"Unable to find component registration for {component} for pinpointer!");
            DebugTools.Assert(false);
            return;
        }

        var target = FindNextSunriseTargetFromComponent(ent.Owner, registration.Type, ent.Comp.Target);
        if (target == null || target == ent.Comp.Target)
            return;

        SetTarget(ent.AsNullable(), target);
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
