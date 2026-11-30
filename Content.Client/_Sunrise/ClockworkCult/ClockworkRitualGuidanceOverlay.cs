using System.Numerics;
using Content.Client.Waypointer;
using Content.Shared._Sunrise.ClockworkCult.Components;
using Content.Shared.Waypointer;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.Player;
using Robust.Shared.Enums;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Client._Sunrise.ClockworkCult;

/// <summary>
/// Личные указатели к ритуальным зонам и зарядным маякам: стрелка upstream, кольцо прибытия и недоступная цель без подписей.
/// </summary>
public sealed partial class ClockworkRitualGuidanceOverlay : Overlay
{
    private const float InnerArrivalRadius = 0.85f;
    private const float OuterArrivalRadius = 0.9f;
    private const float ArrivalMarkerLength = 1.02f;

    [Dependency] private IEntityManager _entities = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private IGameTiming _timing = default!;

    private readonly WaypointerOverlay _arrows;
    private readonly TransformSystem _transform;
    private static readonly ProtoId<WaypointerPrototype> Waypointer = "SunriseRitualWaypointer";
    private static readonly ProtoId<WaypointerPrototype> RechargeWaypointer = "SunriseCogscarabRechargeWaypointer";
    private static readonly Color Gold = Color.FromHex("#FFD166");

    public override OverlaySpace Space => OverlaySpace.WorldSpace;

    public ClockworkRitualGuidanceOverlay()
    {
        IoCManager.InjectDependencies(this);
        _transform = _entities.System<TransformSystem>();
        _arrows = new WaypointerOverlay();
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        if (_player.LocalEntity is not { } uid ||
            !_entities.TryGetComponent<TransformComponent>(uid, out var xform) || xform.MapID != args.MapId ||
            _entities.GetComponent<MetaDataComponent>(uid).EntityPaused)
            return;

        MapCoordinates target;
        ClockworkRitualGuidanceState state;
        var prototype = Waypointer;
        // Для скарабея поиск зарядки имеет приоритет: два указателя одновременно не перекрывают друг друга.
        if (_entities.TryGetComponent<CogscarabRechargeGuidanceComponent>(uid, out var recharge))
        {
            target = recharge.Target;
            state = recharge.State;
            prototype = RechargeWaypointer;
        }
        else if (_entities.TryGetComponent<ClockworkRitualGuidanceComponent>(uid, out var ritual) &&
                 ritual.ExpiresAt > _timing.CurTime)
        {
            target = ritual.Target;
            state = ritual.State;
        }
        else
            return;

        var center = _transform.GetRenderWorldPosition(uid);
        var handle = args.WorldHandle;
        if (state == ClockworkRitualGuidanceState.Tracking && target.MapId == args.MapId)
        {
            _arrows.DrawSunriseGuidanceArrow(handle, _prototypes.Index(prototype), center, target.Position);
            return;
        }

        if (state == ClockworkRitualGuidanceState.InsideZone && target.MapId == args.MapId)
        {
            handle.DrawCircle(center, InnerArrivalRadius, Gold, false);
            handle.DrawCircle(center, OuterArrivalRadius, Gold, false);
            for (var i = 0; i < 4; i++)
            {
                var angle = i * MathF.PI / 2f;
                var direction = new Vector2(MathF.Cos(angle), MathF.Sin(angle));
                handle.DrawLine(center + direction * InnerArrivalRadius, center + direction * ArrivalMarkerLength, Gold);
            }
            return;
        }

        // Разрывы и отсутствие наконечника отличают недоступную цель от прибытия без опоры на цвет.
        for (var i = 0; i < 4; i++)
        for (var segment = 0; segment < 6; segment++)
        {
            var angle = i * MathF.PI / 2f + segment * MathF.PI / 36f;
            var next = angle + MathF.PI / 36f;
            handle.DrawLine(center + new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * InnerArrivalRadius,
                center + new Vector2(MathF.Cos(next), MathF.Sin(next)) * InnerArrivalRadius, Gold.WithAlpha(0.5f));
        }
    }
}
