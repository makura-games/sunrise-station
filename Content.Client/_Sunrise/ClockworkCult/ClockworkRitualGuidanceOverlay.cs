using System.Numerics;
using Content.Client.Waypointer;
using Content.Shared._Sunrise.ClockworkCult.Components;
using Content.Shared.Waypointer;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.Player;
using Robust.Shared.Enums;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Client._Sunrise.ClockworkCult;

/// <summary>
/// Личная стрелка upstream, кольцо прибытия и разорванная дуга недоступной цели. Подписей нет.
/// </summary>
public sealed partial class ClockworkRitualGuidanceOverlay : Overlay
{
    [Dependency] private IEntityManager _entities = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;
    [Dependency] private IGameTiming _timing = default!;

    private readonly WaypointerOverlay _arrows;
    private readonly TransformSystem _transform;
    private static readonly ProtoId<WaypointerPrototype> Waypointer = "SunriseRitualWaypointer";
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
            !_entities.TryGetComponent<ClockworkRitualGuidanceComponent>(uid, out var guidance) ||
            guidance.ExpiresAt <= _timing.CurTime ||
            !_entities.TryGetComponent<TransformComponent>(uid, out var xform) || xform.MapID != args.MapId ||
            _entities.GetComponent<MetaDataComponent>(uid).EntityPaused)
            return;

        var center = _transform.GetRenderWorldPosition(uid);
        var handle = args.WorldHandle;
        if (guidance.State == ClockworkRitualGuidanceState.Tracking && guidance.Target.MapId == args.MapId)
        {
            _arrows.DrawSunriseRitualArrow(handle, _prototypes.Index(Waypointer), center, guidance.Target.Position);
            return;
        }

        if (guidance.State == ClockworkRitualGuidanceState.InsideZone && guidance.Target.MapId == args.MapId)
        {
            handle.DrawCircle(center, 0.85f, Gold, false);
            handle.DrawCircle(center, 0.9f, Gold, false);
            for (var i = 0; i < 4; i++)
            {
                var angle = i * MathF.PI / 2f;
                var direction = new Vector2(MathF.Cos(angle), MathF.Sin(angle));
                handle.DrawLine(center + direction * 0.85f, center + direction * 1.02f, Gold);
            }
            return;
        }

        // Разрывы и отсутствие наконечника отличают недоступную цель от прибытия без опоры на цвет.
        for (var i = 0; i < 4; i++)
        for (var segment = 0; segment < 6; segment++)
        {
            var angle = i * MathF.PI / 2f + segment * MathF.PI / 36f;
            var next = angle + MathF.PI / 36f;
            handle.DrawLine(center + new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * 0.85f,
                center + new Vector2(MathF.Cos(next), MathF.Sin(next)) * 0.85f, Gold.WithAlpha(0.5f));
        }
    }
}
