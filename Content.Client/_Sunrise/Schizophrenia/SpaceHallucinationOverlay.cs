using System.Numerics;
using Content.Client.Parallax;
using Content.Client.Parallax.Managers;
using Content.Shared.CCVar;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Shared.Configuration;
using Robust.Shared.Enums;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Client._Sunrise.Schizophrenia;

/// <summary>
/// Клиентский экранный оверлей, перекрывающий мир космическим параллаксом текущей карты и отрисовывающий поверх только самого игрока.
/// </summary>
public sealed partial class SpaceHallucinationOverlay : Overlay
{
    [Dependency] private IEntityManager _entManager = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPrototypeManager _prototypeManager = default!;
    [Dependency] private IConfigurationManager _configurationManager = default!;
    [Dependency] private IParallaxManager _manager = default!;

    private static readonly Vector2 PlayerScale = new(2f, 2f);

    private readonly TransformSystem _xformSystem;
    private readonly ParallaxSystem _parallax;
    private readonly EntityUid _player;

    public override OverlaySpace Space => OverlaySpace.ScreenSpace;

    public SpaceHallucinationOverlay(EntityUid player)
    {
        IoCManager.InjectDependencies(this);
        _xformSystem = _entManager.System<TransformSystem>();
        _parallax = _entManager.System<ParallaxSystem>();
        _player = player;
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        if (args.ViewportControl == null || args.MapId == MapId.Nullspace)
            return;

        var handle = args.ScreenHandle;
        var screenBounds = args.ViewportBounds;

        handle.DrawRect(screenBounds, Color.Black);

        if (_configurationManager.GetCVar(CCVars.ParallaxEnabled))
        {
            var position = args.Viewport.Eye?.Position.Position ?? Vector2.Zero;
            var zoom = args.Viewport.Eye?.Zoom ?? Vector2.One;
            var layers = _parallax.GetParallaxLayers(args.MapId);
            var realTime = (float)_timing.RealTime.TotalSeconds;

            foreach (var layer in layers)
            {
                var shader = !string.IsNullOrEmpty(layer.Config.Shader)
                    ? _prototypeManager.Index<ShaderPrototype>(layer.Config.Shader).Instance()
                    : null;

                handle.UseShader(shader);
                var tex = layer.Texture;

                // Размер слоя в экранных пикселях с учётом зума камеры
                var worldSize = (tex.Size / (float)EyeManager.PixelsPerMeter) * layer.Config.Scale;
                var screenSize = worldSize * EyeManager.PixelsPerMeter / zoom;
                if (screenSize.X <= 1f || screenSize.Y <= 1f)
                    continue;

                var home = layer.Config.WorldHomePosition + _manager.ParallaxAnchor;
                var scrolled = layer.Config.Scrolling * realTime;

                var originWorld = (position - home) * layer.Config.Slowness + scrolled + home + layer.Config.WorldAdjustPosition - worldSize / 2f;
                var originScreen = args.ViewportControl.WorldToScreen(originWorld);

                if (layer.Config.Tiled)
                {
                    var startX = screenBounds.Left + ((originScreen.X - screenBounds.Left) % screenSize.X) - screenSize.X;
                    var startY = screenBounds.Top + ((originScreen.Y - screenBounds.Top) % screenSize.Y) - screenSize.Y;

                    for (var x = startX; x < screenBounds.Right; x += screenSize.X)
                    {
                        for (var y = startY; y < screenBounds.Bottom; y += screenSize.Y)
                        {
                            handle.DrawTextureRect(tex, UIBox2.FromDimensions(new Vector2(x, y), screenSize));
                        }
                    }
                }
                else
                {
                    handle.DrawTextureRect(tex, UIBox2.FromDimensions(originScreen, screenSize));
                }
            }

            handle.UseShader(null);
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
