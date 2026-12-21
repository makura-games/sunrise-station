using System.Numerics;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Shared.Enums;
using Robust.Shared.Random;

namespace Content.Client._Sunrise.Schizophrenia;

/// <summary>
/// Клиентский экранный оверлей, перекрывающий мир пустотой космоса со звёздами и отрисовывающий поверх только самого игрока.
/// </summary>
public sealed class SpaceHallucinationOverlay : Overlay
{
    private const int StarCount = 180;
    private static readonly Vector2 PlayerScale = new(2f, 2f);

    private readonly IEntityManager _entManager;
    private readonly TransformSystem _xformSystem;
    private readonly EntityUid _player;
    private readonly List<(Vector2 NormPos, float Size, float Alpha)> _stars = new(StarCount);

    public override OverlaySpace Space => OverlaySpace.ScreenSpace;

    public SpaceHallucinationOverlay(IEntityManager entManager, IRobustRandom random, EntityUid player)
    {
        _entManager = entManager;
        _xformSystem = entManager.System<TransformSystem>();
        _player = player;

        for (var i = 0; i < StarCount; i++)
        {
            var pos = new Vector2(random.NextFloat(0f, 1f), random.NextFloat(0f, 1f));
            var size = random.NextFloat(1.5f, 3.5f);
            var alpha = random.NextFloat(0.3f, 1.0f);
            _stars.Add((pos, size, alpha));
        }
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        if (args.ViewportControl == null)
            return;

        var handle = args.ScreenHandle;
        var screenBounds = args.ViewportBounds;

        handle.DrawRect(screenBounds, Color.Black);

        foreach (var (normPos, size, alpha) in _stars)
        {
            var starPos = screenBounds.TopLeft + screenBounds.Size * normPos;
            var rect = UIBox2.FromDimensions(starPos, new Vector2(size, size));
            handle.DrawRect(rect, Color.White.WithAlpha(alpha));
        }

        if (_entManager.EntityExists(_player) &&
            _entManager.TryGetComponent<TransformComponent>(_player, out var xform))
        {
            var (worldPos, worldRot) = _xformSystem.GetWorldPositionRotation(xform);
            var screenPos = args.ViewportControl.WorldToScreen(worldPos);

            handle.DrawEntity(_player, screenPos, PlayerScale, worldRot, Angle.Zero, xform.LocalRotation.GetCardinalDir());
        }
    }
}
