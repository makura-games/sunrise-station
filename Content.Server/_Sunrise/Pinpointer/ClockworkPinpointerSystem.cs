using System.Numerics;
using Content.Server._Sunrise.ClockworkCult.GameRule;
using Content.Shared._Sunrise.ClockworkCult;
using Content.Shared._Sunrise.ClockworkCult.Components;
using Content.Shared.Interaction;
using Content.Shared.Pinpointer;
using Content.Shared.Popups;

// ReSharper disable once CheckNamespace
namespace Content.Server.Pinpointer;

/// <summary>Выбирает доступную зону или деталь в зависимости от стадии ритуала.</summary>
public sealed partial class ClockworkPinpointerSystem : EntitySystem
{
    [Dependency] private PinpointerSystem _pinpointer = default!;
    [Dependency] private ClockworkCultRuleSystem _ruleSystem = default!;
    [Dependency] private EntityQuery<TransformComponent> _xformQuery = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private EntityQuery<PinpointerComponent> _pinpointerQuery = default!;
    [Dependency] private EntityQuery<ClockworkCultistComponent> _cultistQuery = default!;

    private static readonly ClockworkPartType[] Modes = [.. ClockworkParts.Types];

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<ClockworkPinpointerComponent, ActivateInWorldEvent>(OnPinpointerActivate,
            before: [typeof(PinpointerSystem)]);
    }

    private void OnPinpointerActivate(Entity<ClockworkPinpointerComponent> ent, ref ActivateInWorldEvent args)
    {
        if (args.Handled || !args.Complex)
            return;

        // Всегда перехватываем активацию (даже для не-культистов), чтобы клик не проваливался в ванильный PinpointerSystem.
        args.Handled = true;
        TryCyclePinpointerMode(ent, args.User);
    }

    /// <summary>
    /// Переключает компас на следующую ритуальную зону или оставшуюся небесную печать.
    /// </summary>
    public bool TryCyclePinpointerMode(Entity<ClockworkPinpointerComponent> ent, EntityUid user)
    {
        if (!CanCyclePinpointerMode(ent, user))
            return false;

        DoCyclePinpointerMode(ent, user);
        return true;
    }

    /// <summary>
    /// Проверяет, может ли пользователь переключить режим заводного указателя.
    /// </summary>
    public bool CanCyclePinpointerMode(Entity<ClockworkPinpointerComponent> ent, EntityUid user, bool quiet = false)
    {
        if (!_cultistQuery.HasComponent(user))
            return false;

        return _pinpointerQuery.HasComponent(ent.Owner);
    }

    private void DoCyclePinpointerMode(Entity<ClockworkPinpointerComponent> ent, EntityUid user)
    {
        if (!_pinpointerQuery.TryGetComponent(ent.Owner, out var pinpointer))
            return;

        var rule = _ruleSystem.GetRule();
        if (rule?.Stage == ClockworkCultStage.NeedHeart)
        {
            DoCycleRitualZone(ent, pinpointer, user, rule);
            return;
        }

        if (rule?.Stage != ClockworkCultStage.BreakSeals)
        {
            ClearPinpointer(ent, pinpointer);
            _popup.PopupEntity(Loc.GetString("clockwork-pinpointer-no-current-targets"), ent.Owner, user);
            return;
        }

        // Автоматическое обновление цели не считается первым нажатием.
        var startIndex = ent.Comp.ModeInitialized ? Array.IndexOf(Modes, ent.Comp.TargetMode) + 1 : 0;
        if (TrySelectPart(ent, pinpointer, startIndex, out var target))
        {
            ent.Comp.ModeInitialized = true;
            var source = _transform.GetMapCoordinates(user);
            var destination = _transform.GetMapCoordinates(target);
            var message = source.MapId == destination.MapId
                ? Loc.GetString("clockwork-pinpointer-target-distance",
                    ("part", Name(target)),
                    ("distance", (int) MathF.Round(Vector2.Distance(source.Position, destination.Position))))
                : Loc.GetString(GetPinpointerModeLocKey(ent.Comp.TargetMode));
            _popup.PopupEntity(message, ent.Owner, user);
            return;
        }

        ClearPinpointer(ent, pinpointer);
        _popup.PopupEntity(Loc.GetString("clockwork-pinpointer-no-targets"), ent.Owner, user);
    }

    private void DoCycleRitualZone(Entity<ClockworkPinpointerComponent> ent, PinpointerComponent pinpointer,
        EntityUid user, ClockworkCultRuleComponent rule)
    {
        _ruleSystem.RefreshRitualZones(rule);
        var source = _transform.GetMapCoordinates(user);
        var count = rule.RitualZones.Count;
        for (var step = 1; step <= count; step++)
        {
            var index = (ent.Comp.RitualZoneIndex + step) % count;
            if (!TryPointAtZone(ent, pinpointer, rule, index))
                continue;

            var zone = rule.RitualZones[index];
            var target = _transform.ToMapCoordinates(zone.Coords);
            var inside = _ruleSystem.IsInRitualZone(zone.Coords, Transform(user).Coordinates, rule);
            _popup.PopupEntity(Loc.GetString(inside ? "clockwork-pinpointer-zone-inside" : "clockwork-pinpointer-zone",
                ("zone", zone.Name), ("distance", (int) MathF.Round(Vector2.Distance(source.Position, target.Position)))),
                ent.Owner, user);
            return;
        }

        ClearPinpointer(ent, pinpointer);
        _popup.PopupEntity(Loc.GetString("clockwork-pinpointer-no-ritual-zones"), ent.Owner, user);
    }

    private bool TryPointAtZone(Entity<ClockworkPinpointerComponent> ent, PinpointerComponent pointer,
        ClockworkCultRuleComponent rule, int index)
    {
        if (index < 0 || index >= rule.RitualZones.Count)
            return false;

        var zone = rule.RitualZones[index];
        if (!_ruleSystem.IsRitualZoneAvailable(zone.Coords, rule) ||
            _transform.ToMapCoordinates(zone.Coords).MapId != Transform(ent).MapID)
            return false;

        ent.Comp.ModeInitialized = false;
        ent.Comp.RitualZoneIndex = index;
        _pinpointer.PointAt((ent.Owner, pointer), null, zone.Coords, zone.Name);
        return true;
    }

    private void PointAtPart(Entity<ClockworkPinpointerComponent> ent, PinpointerComponent pointer,
        ClockworkPartType mode, EntityUid part)
    {
        ent.Comp.TargetMode = mode;
        ent.Comp.RitualZoneIndex = -1;
        _pinpointer.PointAt((ent.Owner, pointer), part);
    }

    private void ClearPinpointer(Entity<ClockworkPinpointerComponent> ent, PinpointerComponent pinpointer)
    {
        ent.Comp.ModeInitialized = false;
        ent.Comp.RitualZoneIndex = -1;
        _pinpointer.PointAt((ent.Owner, pinpointer), null);
    }

    /// <summary>
    /// Ищет ближайшую небесную деталь заданного типа на той же карте.
    /// </summary>
    private EntityUid? FindPartByType(EntityUid sourceUid, ClockworkPartType partType)
    {
        if (!_xformQuery.TryComp(sourceUid, out var sourceXform))
            return null;

        var mapId = sourceXform.MapID;
        var sourceWorldPos = _transform.GetWorldPosition(sourceXform);

        EntityUid? nearest = null;
        var nearestDistSq = float.MaxValue;

        var query = EntityQueryEnumerator<ClockworkPartComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var part, out var xform))
        {
            if (part.PartType != partType ||
                xform.MapID != mapId ||
                TerminatingOrDeleted(uid) ||
                EntityManager.IsQueuedForDeletion(uid))
            {
                continue;
            }

            var distSq = (_transform.GetWorldPosition(xform) - sourceWorldPos).LengthSquared();
            if (distSq < nearestDistSq)
            {
                nearestDistSq = distSq;
                nearest = uid;
            }
        }

        return nearest;
    }

    public void RefreshActive()
    {
        var rule = _ruleSystem.GetRule();
        if (rule?.Stage == ClockworkCultStage.NeedHeart)
            _ruleSystem.RefreshRitualZones(rule);

        var query = EntityQueryEnumerator<ClockworkPinpointerComponent, PinpointerComponent>();
        while (query.MoveNext(out var uid, out var mode, out var pointer))
        {
            if (!pointer.IsActive)
                continue;

            if (rule?.Stage == ClockworkCultStage.NeedHeart &&
                TryPointAtZone((uid, mode), pointer, rule, mode.RitualZoneIndex))
                continue;

            if (rule?.Stage == ClockworkCultStage.BreakSeals)
            {
                if (FindPartByType(uid, mode.TargetMode) is { } current)
                {
                    PointAtPart((uid, mode), pointer, mode.TargetMode, current);
                    continue;
                }

                if (TrySelectPart((uid, mode), pointer, 0, out _))
                    continue;
            }

            ClearPinpointer((uid, mode), pointer);
        }
    }

    private bool TrySelectPart(Entity<ClockworkPinpointerComponent> ent, PinpointerComponent pointer,
        int start, out EntityUid target)
    {
        for (var i = 0; i < Modes.Length; i++)
        {
            var mode = Modes[(start + i) % Modes.Length];
            if (FindPartByType(ent.Owner, mode) is not { } part)
                continue;

            target = part;
            PointAtPart(ent, pointer, mode, part);
            return true;
        }
        target = default;
        return false;
    }

    private static LocId GetPinpointerModeLocKey(ClockworkPartType mode)
    {
        return mode switch
        {
            ClockworkPartType.Dial => "clockwork-pinpointer-mode-dial",
            ClockworkPartType.Upper => "clockwork-pinpointer-mode-upper",
            ClockworkPartType.Lower => "clockwork-pinpointer-mode-lower",
            _ => "clockwork-pinpointer-mode-dial",
        };
    }
}
