using System.Numerics;
using Content.Client.Viewport;
using Content.Shared._Sunrise.Effects;
using Robust.Client.Graphics;
using Robust.Client.State;
using Robust.Shared.Enums;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Client._Sunrise.Effects;

/// <summary>
/// Мировой оверлей универсальных расширяющихся световых волн (<see cref="SunriseExpandingWaveEvent"/>).
/// Не запрашивает копирование экранного буфера и поддерживает до 24 одновременных волн.
/// </summary>
public sealed partial class SunriseExpandingWaveOverlay : Overlay
{
    private static readonly ProtoId<ShaderPrototype> WaveShader = "SunriseExpandingWave";
    private const int MaxActiveWaves = 24;

    [Dependency] private IStateManager _stateManager = default!;
    [Dependency] private IEyeManager _eyeManager = default!;
    [Dependency] private IPrototypeManager _prototypeManager = default!;

    public override OverlaySpace Space => OverlaySpace.WorldSpace;
    public override bool RequestScreenTexture => false;

    public bool Active => _waves.Count > 0;

    private readonly ShaderPrototype? _waveShaderProto;
    private readonly List<ShaderInstance> _shaderPool = new();
    private readonly List<ActiveWave> _waves = new();
    private bool _reducedMotion;

    private sealed class ActiveWave
    {
        public uint WaveId;
        public MapId MapId;
        public Vector2 Epicenter;
        public float Radius;
        public float MaxRadius;
        public float Speed;
        public float TrailWidth;
        public float OuterGlow;
        public Vector3 CoreColor;
        public Vector3 CrestColor;
        public Vector3 TrailColor;
        public float Opacity;
        public float ShimmerStrength;
        public float FadeStartRatio;
    }

    public SunriseExpandingWaveOverlay()
    {
        IoCManager.InjectDependencies(this);

        _prototypeManager.TryIndex(WaveShader, out _waveShaderProto);
    }

    private ShaderInstance? GetOrCreateShader(int slot)
    {
        if (_waveShaderProto == null || slot < 0 || slot >= MaxActiveWaves)
            return null;

        while (_shaderPool.Count <= slot)
            _shaderPool.Add(_waveShaderProto.InstanceUnique());

        if (_shaderPool[slot].Disposed)
            _shaderPool[slot] = _waveShaderProto.InstanceUnique();

        return _shaderPool[slot];
    }

    /// <summary>
    /// Освобождает все экземпляры шейдеров из пула.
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

    /// <summary>
    /// Управляет упрощённым режимом без мерцания шлейфа (<c>CCVars.ReducedMotion</c>).
    /// </summary>
    public void SetReducedMotion(bool reducedMotion)
    {
        _reducedMotion = reducedMotion;
    }

    /// <summary>
    /// Добавляет новую волну в пул активных волн (или обновляет существующую при совпадении <see cref="SunriseExpandingWaveEvent.WaveId"/>).
    /// </summary>
    public void AddWave(SunriseExpandingWaveEvent ev)
    {
        if (ev.MapId == MapId.Nullspace || ev.MaxRadius <= SunriseWaveLimits.MinimumRadius)
            return;

        if (ev.WaveId != 0)
        {
            for (var i = _waves.Count - 1; i >= 0; i--)
            {
                if (_waves[i].WaveId == ev.WaveId)
                    _waves.RemoveAt(i);
            }
        }

        while (_waves.Count >= MaxActiveWaves)
        {
            var removeIdx = -1;
            for (var i = 0; i < _waves.Count; i++)
            {
                if (_waves[i].WaveId == 0)
                {
                    removeIdx = i;
                    break;
                }
            }

            _waves.RemoveAt(removeIdx >= 0 ? removeIdx : 0);
        }

        _waves.Add(new ActiveWave
        {
            WaveId = ev.WaveId,
            MapId = ev.MapId,
            Epicenter = ev.Epicenter,
            Radius = Math.Max(0f, ev.StartRadius),
            MaxRadius = Math.Max(SunriseWaveLimits.MinimumRenderedRadius, ev.MaxRadius),
            Speed = Math.Max(SunriseWaveLimits.MinimumSpeed, ev.Speed),
            TrailWidth = Math.Max(SunriseWaveLimits.MinimumTrailWidth, ev.TrailWidth),
            OuterGlow = MathF.Max(SunriseWaveLimits.MinimumRenderedOuterGlow, ev.OuterGlow),
            CoreColor = new Vector3(ev.CoreColor.R, ev.CoreColor.G, ev.CoreColor.B),
            CrestColor = new Vector3(ev.CrestColor.R, ev.CrestColor.G, ev.CrestColor.B),
            TrailColor = new Vector3(ev.TrailColor.R, ev.TrailColor.G, ev.TrailColor.B),
            Opacity = Math.Clamp(ev.Opacity, 0f, 1f),
            ShimmerStrength = Math.Clamp(ev.ShimmerStrength, 0f, 1f),
            FadeStartRatio = Math.Clamp(ev.FadeStartRatio, 0f, SunriseWaveLimits.MaximumFadeStartRatio),
        });
    }

    /// <summary>
    /// Останавливает управляемую волну по её идентификатору.
    /// </summary>
    public void StopWave(uint waveId)
    {
        if (waveId == 0)
            return;

        for (var i = _waves.Count - 1; i >= 0; i--)
        {
            if (_waves[i].WaveId == waveId)
                _waves.RemoveAt(i);
        }
    }

    /// <summary>
    /// Мгновенно очищает все активные волны.
    /// </summary>
    public void Reset()
    {
        _waves.Clear();
    }

    protected override void FrameUpdate(FrameEventArgs args)
    {
        if (_waves.Count == 0)
            return;

        var dt = args.DeltaSeconds;
        for (var i = _waves.Count - 1; i >= 0; i--)
        {
            var wave = _waves[i];
            wave.Radius += wave.Speed * dt;
            if (wave.Radius >= wave.MaxRadius)
                _waves.RemoveAt(i);
        }
    }

    protected override bool BeforeDraw(in OverlayDrawArgs args)
    {
        if (_waves.Count == 0 || _waveShaderProto == null)
            return false;

        if (_stateManager.CurrentState is not IMainViewportState)
            return false;

        if (args.Viewport.Eye != _eyeManager.CurrentEye)
            return false;

        for (var i = 0; i < _waves.Count; i++)
        {
            if (_waves[i].MapId == args.MapId)
                return true;
        }

        return false;
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        if (_waveShaderProto == null || args.Viewport.Eye == null || _waves.Count == 0)
            return;

        var handle = args.WorldHandle;
        try
        {
            handle.SetTransform(Matrix3x2.Identity);

            var reducedMotionVal = _reducedMotion ? 1.0f : 0.0f;
            var shaderSlot = 0;

            for (var i = 0; i < _waves.Count; i++)
            {
                var wave = _waves[i];
                if (wave.MapId != args.MapId)
                    continue;

                var outerRadius = wave.Radius + wave.OuterGlow;
                var waveBox = Box2.CenteredAround(wave.Epicenter, new Vector2(outerRadius * 2f, outerRadius * 2f));
                if (!waveBox.Intersects(args.WorldAABB))
                    continue;

                var waveShader = GetOrCreateShader(shaderSlot++);
                if (waveShader == null)
                    break;

                handle.UseShader(waveShader);
                waveShader.SetParameter("quadHalfSize", outerRadius);
                waveShader.SetParameter("waveRadius", wave.Radius);
                waveShader.SetParameter("maxRadius", wave.MaxRadius);
                waveShader.SetParameter("trailWidth", wave.TrailWidth);
                waveShader.SetParameter("outerGlow", wave.OuterGlow);
                waveShader.SetParameter("fadeStartRatio", wave.FadeStartRatio);
                waveShader.SetParameter("coreColor", wave.CoreColor);
                waveShader.SetParameter("crestColor", wave.CrestColor);
                waveShader.SetParameter("trailColor", wave.TrailColor);
                waveShader.SetParameter("opacity", wave.Opacity);
                waveShader.SetParameter("shimmerStrength", wave.ShimmerStrength);
                waveShader.SetParameter("reducedMotion", reducedMotionVal);

                handle.DrawRect(waveBox, Color.White);
            }
        }
        finally
        {
            handle.UseShader(null);
            handle.SetTransform(Matrix3x2.Identity);
        }
    }
}
