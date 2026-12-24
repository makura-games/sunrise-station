using System.Numerics;
using Robust.Client.Graphics;
using Robust.Shared.Enums;
using Robust.Shared.Map;
using Robust.Shared.Timing;

namespace Content.Client._Sunrise.Modsuit.Overlays;

/// <summary>
/// Рисует поверх стен расходящиеся кольца там, где сонар костюма засёк живых существ.
/// </summary>
public sealed partial class ModsuitSonarOverlay : Overlay
{
    private const int RingCount = 2;

    [Dependency] private IEntityManager _entityManager = default!;
    [Dependency] private IGameTiming _timing = default!;

    private readonly SharedTransformSystem _transform;
    private readonly List<Mark> _marks = new();

    public override OverlaySpace Space => OverlaySpace.WorldSpace;

    public ModsuitSonarOverlay()
    {
        IoCManager.InjectDependencies(this);
        _transform = _entityManager.System<SharedTransformSystem>();
    }

    /// <summary>
    /// Добавляет отметку, которая погаснет через <paramref name="duration"/>.
    /// </summary>
    public void AddMark(EntityCoordinates coordinates, Color color, float radius, TimeSpan duration)
    {
        _marks.Add(new Mark(coordinates, color, radius, _timing.RealTime, duration));
    }

    protected override bool BeforeDraw(in OverlayDrawArgs args)
    {
        _marks.RemoveAll(mark => _timing.RealTime >= mark.Start + mark.Duration);
        return _marks.Count > 0;
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        foreach (var mark in _marks)
        {
            if (!mark.Coordinates.IsValid(_entityManager))
                continue;

            var position = _transform.ToMapCoordinates(mark.Coordinates);
            if (position.MapId == args.MapId)
                DrawMark(args.WorldHandle, position.Position, mark);
        }
    }

    private void DrawMark(DrawingHandleWorld handle, Vector2 position, Mark mark)
    {
        var progress = (float) ((_timing.RealTime - mark.Start) / mark.Duration);
        var color = mark.Color.WithAlpha(1f - progress);

        handle.DrawCircle(position, mark.Radius * 0.25f, color);

        for (var i = 0; i < RingCount; i++)
        {
            var ring = (progress * RingCount + (float) i / RingCount) % 1f;
            handle.DrawCircle(position, mark.Radius * ring, color.WithAlpha(color.A * (1f - ring)), filled: false);
        }
    }

    private readonly record struct Mark(
        EntityCoordinates Coordinates,
        Color Color,
        float Radius,
        TimeSpan Start,
        TimeSpan Duration);
}
