using System.Numerics;
using Content.Client.Viewport;
using Content.Shared._Sunrise.Anomaly;
using Robust.Client.Graphics;
using Robust.Client.State;
using Robust.Shared.Enums;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Client._Sunrise.Anomaly;

/// <summary>
/// Клиентский мировой оверлей, отрисовывающий всплески возврата сущностей временной аномалией.
/// Работает на клиентском времени и не замедляется внутри полей искажения времени.
/// </summary>
public sealed partial class TemporalRecallOverlay : Overlay
{
    private static readonly ProtoId<ShaderPrototype> RecallShader = "SunriseTemporalRecall";
    private const int MaxActiveEffects = 96;
    private const float DepartureDuration = 0.42f;
    private const float ArrivalDuration = 0.56f;
    private const float RespawnDuration = 0.68f;
    private const float MergeDistanceSq = 0.0225f;

    [Dependency] private IStateManager _stateManager = default!;
    [Dependency] private IEyeManager _eyeManager = default!;
    [Dependency] private IPrototypeManager _prototypeManager = default!;
    [Dependency] private IRobustRandom _random = default!;

    public override OverlaySpace Space => OverlaySpace.WorldSpaceBelowFOV;
    public override bool RequestScreenTexture => false;

    public bool Active => _effects.Count > 0;

    private readonly ShaderPrototype? _shaderProto;
    private readonly List<ShaderInstance> _shaderPool = new();
    private readonly List<ActiveRecallEffect> _effects = new();
    private bool _reducedMotion;

    private sealed class ActiveRecallEffect
    {
        public MapId MapId;
        public Vector2 Position;
        public float Radius;
        public float Elapsed;
        public float Duration;
        public float Mode;
        public float Seed;
    }

    public TemporalRecallOverlay()
    {
        IoCManager.InjectDependencies(this);
        _prototypeManager.TryIndex(RecallShader, out _shaderProto);
    }

    /// <summary>
    /// Включает или отключает вращающиеся лучи и мерцающие штрихи для режима снижения укачивания.
    /// </summary>
    public void SetReducedMotion(bool value)
    {
        _reducedMotion = value;
    }

    /// <summary>
    /// Добавляет пакет эффектов возврата с объединением совпадающих точек.
    /// </summary>
    public void AddEffects(IReadOnlyList<TemporalAnomalyRecallEffect> batch)
    {
        for (var i = 0; i < batch.Count; i++)
        {
            var entry = batch[i];
            if (!float.IsFinite(entry.Radius) || entry.Radius <= 0f)
                continue;

            if (entry.Departure is { } departure && IsValidCoordinates(departure))
            {
                AddOrMergeEffect(
                    departure,
                    Math.Clamp(entry.Radius * 1.05f, 0.70f, 1.85f),
                    DepartureDuration,
                    mode: 0f);
            }

            if (IsValidCoordinates(entry.Arrival))
            {
                var mode = entry.Respawned ? 2f : 1f;
                var duration = entry.Respawned ? RespawnDuration : ArrivalDuration;
                var scale = entry.Respawned ? 1.25f : 1.0f;
                AddOrMergeEffect(
                    entry.Arrival,
                    Math.Clamp(entry.Radius * scale, 0.75f, 2.10f),
                    duration,
                    mode);
            }
        }
    }

    /// <summary>
    /// Очищает активные визуальные эффекты.
    /// </summary>
    public void Reset()
    {
        _effects.Clear();
    }

    /// <summary>
    /// Освобождает пул клиентских шейдеров.
    /// </summary>
    public void DisposeShaders()
    {
        for (var i = 0; i < _shaderPool.Count; i++)
        {
            if (!_shaderPool[i].Disposed)
                _shaderPool[i].Dispose();
        }

        _shaderPool.Clear();
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        if (_effects.Count == 0)
            return;

        var dt = Math.Max(0f, args.DeltaSeconds);
        for (var i = _effects.Count - 1; i >= 0; i--)
        {
            var effect = _effects[i];
            effect.Elapsed += dt;
            if (effect.Elapsed >= effect.Duration)
                _effects.RemoveAt(i);
        }
    }

    protected override bool BeforeDraw(in OverlayDrawArgs args)
    {
        if (_effects.Count == 0 || _shaderProto == null)
            return false;

        if (_stateManager.CurrentState is not IMainViewportState)
            return false;

        if (args.Viewport.Eye != _eyeManager.CurrentEye)
            return false;

        for (var i = 0; i < _effects.Count; i++)
        {
            if (_effects[i].MapId == args.MapId)
                return true;
        }

        return false;
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        if (_shaderProto == null || args.Viewport.Eye == null || _effects.Count == 0)
            return;

        var handle = args.WorldHandle;
        try
        {
            handle.SetTransform(Matrix3x2.Identity);
            var reducedMotionVal = _reducedMotion ? 1.0f : 0.0f;
            var shaderSlot = 0;

            for (var i = 0; i < _effects.Count; i++)
            {
                var effect = _effects[i];
                if (effect.MapId != args.MapId)
                    continue;

                var box = Box2.CenteredAround(effect.Position, new Vector2(effect.Radius * 2f));
                if (!box.Intersects(args.WorldAABB))
                    continue;

                var shader = GetOrCreateShader(shaderSlot++);
                if (shader == null)
                    break;

                var progress = effect.Duration > 0f ? Math.Clamp(effect.Elapsed / effect.Duration, 0f, 1f) : 1f;
                handle.UseShader(shader);
                shader.SetParameter("progress", progress);
                shader.SetParameter("mode", effect.Mode);
                shader.SetParameter("seed", effect.Seed);
                shader.SetParameter("reducedMotion", reducedMotionVal);
                handle.DrawRect(box, Color.White);
            }
        }
        finally
        {
            handle.UseShader(null);
            handle.SetTransform(Matrix3x2.Identity);
        }
    }

    private void AddOrMergeEffect(MapCoordinates coordinates, float radius, float duration, float mode)
    {
        var isDeparture = mode < 0.5f;
        for (var i = _effects.Count - 1; i >= 0; i--)
        {
            var existing = _effects[i];
            if (existing.Elapsed > 0.06f || existing.MapId != coordinates.MapId ||
                (existing.Mode < 0.5f) != isDeparture)
                continue;

            if (Vector2.DistanceSquared(existing.Position, coordinates.Position) > MergeDistanceSq)
                continue;

            existing.Radius = Math.Max(existing.Radius, radius);
            existing.Duration = Math.Max(existing.Duration, duration);
            existing.Mode = Math.Max(existing.Mode, mode);
            return;
        }

        if (_effects.Count >= MaxActiveEffects)
            _effects.RemoveAt(0);

        _effects.Add(new ActiveRecallEffect
        {
            MapId = coordinates.MapId,
            Position = coordinates.Position,
            Radius = radius,
            Elapsed = 0f,
            Duration = duration,
            Mode = mode,
            Seed = _random.NextFloat(),
        });
    }

    private ShaderInstance? GetOrCreateShader(int slot)
    {
        if (_shaderProto == null || slot < 0 || slot >= MaxActiveEffects)
            return null;

        while (_shaderPool.Count <= slot)
        {
            _shaderPool.Add(_shaderProto.InstanceUnique());
        }

        if (_shaderPool[slot].Disposed)
            _shaderPool[slot] = _shaderProto.InstanceUnique();

        return _shaderPool[slot];
    }

    private static bool IsValidCoordinates(MapCoordinates coordinates)
    {
        return coordinates.MapId != MapId.Nullspace &&
               float.IsFinite(coordinates.Position.X) &&
               float.IsFinite(coordinates.Position.Y);
    }
}
