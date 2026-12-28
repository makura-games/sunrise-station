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
    [Dependency] private IGameTiming _timing = default!;

    public override OverlaySpace Space => OverlaySpace.WorldSpace;
    public override bool RequestScreenTexture => false;

    public bool Active => _waves.Count > 0;

    private readonly ShaderPrototype? _waveShaderProto;
    private readonly List<ShaderInstance> _shaderPool = new();
    private readonly List<ActiveWave> _waves = new();
    private bool _reducedMotion;
    // Храним недавние остановки для запоздавших сетевых сообщений.
    private const int StopHistoryLimit = MaxActiveWaves * 4;
    private readonly Queue<uint> _stopOrder = new();
    private readonly HashSet<uint> _stopped = new();

    private sealed class ActiveWave
    {
        public uint WaveId;
        public MapId MapId;
        public Vector2 Epicenter;
        public float Radius;
        public float ConfirmedRadius;
        public float ProgressAge;
        public float ProgressSpeed;
        public float NextRadius;
        public TimeSpan LastProgressTime;
        public uint Sequence;
        public bool Managed;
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
        if (_stopped.Contains(ev.WaveId) || ev.MapId == MapId.Nullspace || ev.MaxRadius <= SunriseWaveLimits.MinimumRadius)
            return;

        if (ev.WaveId != 0)
        {
            for (var i = _waves.Count - 1; i >= 0; i--)
            {
                if (_waves[i].WaveId == ev.WaveId)
                    return;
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
            ConfirmedRadius = Math.Max(0f, ev.StartRadius),
            ProgressSpeed = Math.Max(SunriseWaveLimits.MinimumSpeed, ev.Speed),
            NextRadius = Math.Max(0f, ev.StartRadius),
            Managed = ev.Controlled,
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
    /// Обновляет скорость и границы прогноза по подтверждённому сервером радиусу.
    /// </summary>
    public void ApplyProgress(SunriseExpandingWaveProgressEvent ev)
    {
        foreach (var wave in _waves)
        {
            if (wave.WaveId != ev.WaveId || wave.MapId != ev.MapId || !wave.Managed || ev.Sequence <= wave.Sequence)
                continue;
            var radius = Math.Clamp(ev.CompletedRadius, wave.ConfirmedRadius, wave.MaxRadius);
            var elapsed = (float)(ev.ServerTime - wave.LastProgressTime).TotalSeconds;
            if (wave.Sequence != 0 && elapsed > 0f && radius > wave.ConfirmedRadius)
            {
                var speed = Math.Min(wave.Speed * 2f, (radius - wave.ConfirmedRadius) / elapsed);
                wave.ProgressSpeed += (speed - wave.ProgressSpeed) * 0.5f;
            }
            // Учитываем время доставки пакета, чтобы прогноз не начинался с уже устаревшего фронта.
            wave.ProgressAge = Math.Clamp((float)(_timing.CurTime - ev.ServerTime).TotalSeconds, 0f, 0.5f);
            if (wave.Sequence == 0)
                wave.Radius = Math.Max(wave.Radius, radius);
            wave.LastProgressTime = ev.ServerTime;
            wave.Sequence = ev.Sequence;
            wave.ConfirmedRadius = radius;
            wave.NextRadius = Math.Clamp(ev.NextRadius, radius, wave.MaxRadius);
        }
    }

    /// <summary>Возвращает отображаемый радиус, скорость и режим волны.</summary>
    internal (float Radius, float Speed, bool Controlled)? GetWaveState(uint waveId)
    {
        foreach (var wave in _waves)
        {
            if (wave.WaveId == waveId)
                return (wave.Radius, wave.Speed, wave.Managed);
        }
        return null;
    }

    public void StopWave(uint waveId)
    {
        if (waveId == 0)
            return;

        if (_stopped.Add(waveId))
        {
            _stopOrder.Enqueue(waveId);
            if (_stopOrder.Count > StopHistoryLimit)
                _stopped.Remove(_stopOrder.Dequeue());
        }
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
        _stopped.Clear();
        _stopOrder.Clear();
    }

    protected override void FrameUpdate(FrameEventArgs args) => UpdateWaves(args.DeltaSeconds);

    /// <summary>Продвигает отображаемые радиусы между сетевыми обновлениями.</summary>
    internal void UpdateWaves(float dt)
    {
        if (_waves.Count == 0)
            return;

        for (var i = _waves.Count - 1; i >= 0; i--)
        {
            var wave = _waves[i];
            if (wave.Managed)
            {
                wave.ProgressAge += dt;
                // Между пакетами продолжаем движение с измеренной скоростью в пределах серверного запаса прогноза.
                // При потере связи прогноз затухает через полсекунды, а радиус не откатывается назад.
                var target = Math.Min(wave.NextRadius,
                    wave.ConfirmedRadius + wave.ProgressSpeed * Math.Min(wave.ProgressAge, 0.5f));
                var step = wave.ProgressSpeed * dt;
                var correction = Math.Max(0f, target - wave.Radius - step) * (1f - MathF.Exp(-8f * dt));
                wave.Radius = Math.Max(wave.Radius, Math.Min(target, wave.Radius + step + correction));
                continue;
            }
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
                if (wave.MapId != args.MapId || wave.Managed && wave.Radius <= 0)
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
