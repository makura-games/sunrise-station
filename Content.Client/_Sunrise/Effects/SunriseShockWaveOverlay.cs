using System.Numerics;
using Content.Shared._Sunrise.Effects;
using Robust.Client.Graphics;
using Robust.Shared.Enums;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.Client._Sunrise.Effects;

public sealed partial class SunriseShockWaveOverlay : Overlay
{
    private static readonly ProtoId<ShaderPrototype> WaveShader = "SunriseShockWave";
    private const int MaxVisibleWaves = 10;

    [Dependency] private IEntityManager _entities = default!;
    [Dependency] private IPrototypeManager _prototypes = default!;

    private readonly SharedTransformSystem _transform;
    private readonly SunriseShockWaveSystem _waves;
    private readonly Vector2[] _centers = new Vector2[MaxVisibleWaves];
    private readonly Vector2[] _fronts = new Vector2[MaxVisibleWaves];
    private readonly float[] _strengths = new float[MaxVisibleWaves];
    private readonly float[] _distances = new float[MaxVisibleWaves];
    private ShaderInstance? _shader;
    private int _count;

    public override OverlaySpace Space => OverlaySpace.WorldSpaceBelowFOV;
    public override bool RequestScreenTexture => true;

    public SunriseShockWaveOverlay(SunriseShockWaveSystem waves)
    {
        IoCManager.InjectDependencies(this);
        _transform = _entities.System<SharedTransformSystem>();
        _waves = waves;
    }

    protected override bool BeforeDraw(in OverlayDrawArgs args)
    {
        _count = 0;
        if (args.Viewport.Eye is not { } eye || args.MapId == MapId.Nullspace)
            return false;

        foreach (var wave in _waves.LocalWaves)
        {
            if (!wave.Started || !wave.Coordinates.IsValid(_entities))
                continue;

            var center = _transform.ToMapCoordinates(wave.Coordinates);
            if (center.MapId == args.MapId)
                AddWave(args, eye.Position.Position, center.Position, wave.Radius, wave.Strength, wave.Elapsed / wave.Duration);
        }

        var query = _entities.AllEntityQueryEnumerator<SunriseShockWaveComponent, TransformComponent, MetaDataComponent>();
        while (query.MoveNext(out var uid, out var wave, out var xform, out var meta))
        {
            if (xform.MapID != args.MapId || (meta.Flags & MetaDataFlags.Detached) != 0 ||
                wave.Radius <= 0f || wave.Duration <= 0f || wave.Strength <= 0f || _waves.HasLocalWave(uid))
                continue;

            var age = _waves.ServerAge(uid, wave, meta);
            if (age < 0f || age >= wave.Duration)
                continue;

            AddWave(args, eye.Position.Position, _transform.GetWorldPosition(xform), wave.Radius, wave.Strength, age / wave.Duration);
        }

        return _count > 0;
    }

    private void AddWave(in OverlayDrawArgs args, Vector2 eyePosition, Vector2 center, float radius, float strength, float progress)
    {
        var front = radius * progress;
        var halfWidth = MathF.Min(MathF.Min(2.15f, radius * 0.12f), front);
        if (halfWidth <= 0f)
            return;

        var bounds = Box2.CenteredAround(center, new Vector2(2f * (front + halfWidth)));
        if (!bounds.Intersects(args.WorldAABB))
            return;

        var distance = Vector2.DistanceSquared(center, eyePosition);
        var slot = GetSlot(distance);
        if (slot < 0)
            return;

        var screen = args.Viewport.WorldToLocal(center) / (Vector2) args.Viewport.Size;
        _centers[slot] = new Vector2(screen.X, 1f - screen.Y);
        _fronts[slot] = new Vector2(front, halfWidth);
        var rise = Math.Clamp(progress * 18f, 0f, 1f);
        var distanceFalloff = 1f / (1f + 2.5f * progress * progress);
        var fade = Math.Clamp((1f - progress) / 0.34f, 0f, 1f);
        var smoothFade = fade * fade * (3f - 2f * fade);
        _strengths[slot] = Math.Clamp(strength, 0f, 1f) * rise * distanceFalloff * smoothFade;
        _distances[slot] = distance;
    }

    private int GetSlot(float distance)
    {
        if (_count < MaxVisibleWaves)
            return _count++;

        var farthest = 0;
        for (var i = 1; i < _count; i++)
        {
            if (_distances[i] > _distances[farthest])
                farthest = i;
        }

        return distance < _distances[farthest] ? farthest : -1;
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        if (ScreenTexture is not { } screenTexture)
            return;

        _shader ??= _prototypes.Index(WaveShader).InstanceUnique();

        // Оси UV экранной текстуры в мировых координатах, с учётом поворота камеры и масштаба.
        var viewport = args.Viewport;
        var bottomLeft = viewport.LocalToWorld(new Vector2(0f, viewport.Size.Y)).Position;
        var bottomRight = viewport.LocalToWorld(viewport.Size).Position;
        var topLeft = viewport.LocalToWorld(Vector2.Zero).Position;
        _shader.SetParameter("worldAxisX", bottomRight - bottomLeft);
        _shader.SetParameter("worldAxisY", topLeft - bottomLeft);
        _shader.SetParameter("waveCount", _count);
        _shader.SetParameter("waveCenters", _centers);
        _shader.SetParameter("waveFronts", _fronts);
        _shader.SetParameter("waveStrengths", _strengths);
        _shader.SetParameter("SCREEN_TEXTURE", screenTexture);

        var handle = args.WorldHandle;
        handle.SetTransform(Matrix3x2.Identity);
        handle.UseShader(_shader);
        try
        {
            handle.DrawRect(args.WorldBounds, Color.White);
        }
        finally
        {
            handle.UseShader(null);
        }
    }

    protected override void DisposeBehavior()
    {
        _shader?.Dispose();
        ScreenTexture = null;
        base.DisposeBehavior();
    }
}
