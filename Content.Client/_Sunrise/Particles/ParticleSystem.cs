using System.Numerics;
using Content.Shared.Hands.EntitySystems;
using Content.Shared._Sunrise.Particles;
using Content.Shared._Sunrise.Particles.Prototypes;
using Content.Shared._Sunrise.SunriseCCVars;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Shared.Configuration;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;

namespace Content.Client._Sunrise.Particles;

/// <summary>
/// Симулирует эмиттеры частиц на клиенте и рисует их через <see cref="ParticleOverlay"/>.
/// </summary>
public sealed partial class ParticleSystem : EntitySystem
{
    [Dependency] private IOverlayManager _overlayManager = default!;
    [Dependency] private IPrototypeManager _protoManager = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IEyeManager _eye = default!;
    [Dependency] private IResourceCache _resourceCache = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private ParticleVisualAnchorSystem _anchors = default!;
    [Dependency] private SharedPhysicsSystem _physics = default!;
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private EntityQuery<PhysicsComponent> _physicsQuery = default!;
    [Dependency] private EntityQuery<SpriteComponent> _spriteQuery = default!;

    /// <summary>Запас за границей экрана, в пределах которого эмиттеры ещё симулируются и рисуются.</summary>
    internal const float EmitterCullMargin = 4f;

    /// <summary>Квадрат минимальной длины вектора, задающего направление эмиссии.</summary>
    internal const float MinDirectionLengthSquared = 0.0001f;

    // Вся симуляция идёт на CPU в одном потоке с игрой. В изолированном тесте FPS проседал около 26 000 частиц,
    // в настоящем раунде запас гораздо меньше, поэтому предел намеренно держится далеко от этой цифры.
    private const int HardMaxParticles = 8000;
    private const int HardMaxEmitters = 512;

    /// <summary>Предел частиц на критичный эмиттер, пока качество ниже высокого.</summary>
    private const int CriticalMaxParticles = 64;

    /// <summary>Бюджет, который остаётся критичным эффектам при выключенной косметике.</summary>
    private const int CriticalMinimumBudget = 512;

    /// <summary>Резерв слотов для критичных эмиттеров и их предел при выключенных частицах.</summary>
    private const int MaxCriticalEmittersWhenOff = 8;

    private const float MaxIntensity = 8f;
    private const float MinParticleLifetime = 0.05f;

    // Доля общего бюджета, доступная эффектам каждого приоритета.
    private const float DecorativeBudgetFraction = 0.7f;
    private const float AmbientBudgetFraction = 0.85f;
    private const float InteractionBudgetFraction = 0.95f;

    // Индексируются значением ParticleQualityLevel.
    private static readonly float[] QualityMultipliers = [0f, 0.25f, 0.5f, 1f];
    private static readonly int[] QualityBudgets = [0, 2250, 5500, 8000];

    private readonly List<ActiveEmitter> _emitters = new();
    private readonly List<(ProtoId<ParticleEffectPrototype> Id, MapCoordinates Coords, int Depth)> _pendingSubEmitters = new();
    private readonly Stack<ParticleData> _particlePool = new(HardMaxParticles);

    private readonly Dictionary<string, (Texture[] Frames, float[] Delays)> _frameCache = new();
    private readonly Dictionary<string, CompiledParticleEffect> _compiledEffects = new();
    private readonly HashSet<string> _frameResolveFailures = new();
    // Ошибка о неподходящем дочернем эффекте пишется один раз, а не на каждую частицу.
    private readonly HashSet<ProtoId<ParticleEffectPrototype>> _rejectedSubEmitters = new();

    // Сначала основная камера, затем вьюпорты, нарисованные за прошлый кадр.
    private readonly List<ParticleView> _views = new();

    private ParticleOverlay _overlay = default!;
    private int _liveParticleCount;
    private ParticleQualityLevel _quality;
    private int _globalBudget;
    private int _configuredGlobalBudget = HardMaxParticles;

    public override void Initialize()
    {
        base.Initialize();

        // Иначе частицы отстают на кадр от сущностей и поворота камеры.
        UpdatesAfter.Add(typeof(TransformSystem));
        UpdatesAfter.Add(typeof(EyeSystem));
        UpdatesAfter.Add(typeof(ParticleOrchestraSystem));

        _overlay = new ParticleOverlay(this);
        _overlayManager.AddOverlay(_overlay);

        Subs.CVar(_cfg, SunriseCCVars.ParticleQuality, OnQualityChanged, true);
        Subs.CVar(_cfg, SunriseCCVars.ParticleGlobalBudget, OnGlobalBudgetChanged, true);
    }

    public override void Shutdown()
    {
        base.Shutdown();

        _overlayManager.RemoveOverlay(_overlay);
        ReleaseAllEmitters();
        _pendingSubEmitters.Clear();
        _particlePool.Clear();
        _frameCache.Clear();
        _compiledEffects.Clear();
        _frameResolveFailures.Clear();
        _rejectedSubEmitters.Clear();
        _views.Clear();
        _liveParticleCount = 0;
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);

        var eye = _eye.CurrentEye;
        var mainBounds = new Box2Rotated(_eye.GetWorldViewport().Enlarged(EmitterCullMargin));
        _views.Insert(0, new ParticleView(eye.Position.MapId, mainBounds, (float)eye.Rotation));

        for (var i = _emitters.Count - 1; i >= 0; i--)
        {
            var emitter = _emitters[i];

            // Позиция и скорость привязанного эмиттера обновляются и вне экрана.
            UpdateEmitterTransform(emitter, frameTime);

            if (!emitter.Suppressed && TryGetView(emitter.MapCoords, out var view))
                TickEmitter(emitter, frameTime, view.EyeAngle);
            else
                AgeIdleEmitter(emitter, frameTime);

            if (emitter.Exhausted && emitter.Particles.Count == 0)
                RecycleEmitterAt(i);
        }

        _views.Clear();

        // Запуск дочернего эмиттера может добавить новые записи в список, поэтому обход идёт по индексу.
        for (var index = 0; index < _pendingSubEmitters.Count; index++)
        {
            var (id, coords, depth) = _pendingSubEmitters[index];
            SpawnEffect(id, coords, new ParticleSpawnSettings { SubEmitterDepth = depth });
        }

        _pendingSubEmitters.Clear();
    }

    private void OnQualityChanged(int quality)
    {
        var clamped = Math.Clamp(quality, (int)ParticleQualityLevel.Off, (int)ParticleQualityLevel.High);
        // Иначе выпадающий список в настройках показывает значение, которого нет среди вариантов.
        if (clamped != quality)
        {
            _cfg.SetCVar(SunriseCCVars.ParticleQuality, clamped);
            return;
        }

        var oldQuality = _quality;
        _quality = (ParticleQualityLevel)clamped;
        RecalculateGlobalBudget();

        if (oldQuality != ParticleQualityLevel.Off && _quality == ParticleQualityLevel.Off)
            KillCosmeticParticles();
    }

    private void OnGlobalBudgetChanged(int budget)
    {
        _configuredGlobalBudget = Math.Clamp(budget, 0, HardMaxParticles);
        RecalculateGlobalBudget();
    }

    private void RecalculateGlobalBudget()
    {
        _globalBudget = Math.Min(_configuredGlobalBudget, QualityBudgets[(int)_quality]);
    }

    [SubscribeLocalEvent]
    private void OnPrototypesReloaded(PrototypesReloadedEventArgs args)
    {
        _overlay.ClearShaderCache();

        if (!args.WasModified<ParticleEffectPrototype>())
            return;

        _frameCache.Clear();
        _compiledEffects.Clear();
        _frameResolveFailures.Clear();
        _rejectedSubEmitters.Clear();

        foreach (var emitter in _emitters)
        {
            if (!_protoManager.TryIndex<ParticleEffectPrototype>(emitter.Proto.ID, out var proto))
            {
                emitter.Exhausted = true;
                continue;
            }

            emitter.Proto = proto;
            emitter.Compiled = GetCompiledEffect(proto);
            emitter.Frames = Array.Empty<Texture>();
            emitter.Delays = Array.Empty<float>();
            emitter.AnimFrame = 0;
            emitter.AnimTimer = 0f;
            ResolveFrames(emitter);
            ResetFiredBursts(emitter);

            if (emitter.Frames.Length == 0)
                emitter.Exhausted = true;
        }
    }

    /// <summary>
    /// Запоминает нарисованный вьюпорт: эмиттеры в его границах симулируются и вне основного экрана.
    /// </summary>
    public void AddDrawnView(in ParticleView view)
    {
        _views.Add(view);
    }

    private bool TryGetView(MapCoordinates coords, out ParticleView view)
    {
        foreach (var candidate in _views)
        {
            if (candidate.MapId != coords.MapId || !candidate.Bounds.Contains(coords.Position))
                continue;

            view = candidate;
            return true;
        }

        view = default;
        return false;
    }

    private ActiveEmitter CreateEmitter(ParticleEffectPrototype proto, MapCoordinates coords, EntityUid? attached)
    {
        var emitter = new ActiveEmitter
        {
            Proto = proto,
            Compiled = GetCompiledEffect(proto),
            MapCoords = coords,
            AttachedEntity = attached,
            EffectiveEmitAngle = (float)proto.EmitAngle.Theta,
        };
        ResolveFrames(emitter);
        ResetFiredBursts(emitter);
        return emitter;
    }

    // Всплески, время которых уже прошло, считаются сработавшими.
    private static void ResetFiredBursts(ActiveEmitter emitter)
    {
        emitter.FiredBursts.Clear();
        foreach (var time in emitter.Compiled.BurstTimes)
            emitter.FiredBursts.Add(emitter.Age > time);
    }

    private CompiledParticleEffect GetCompiledEffect(ParticleEffectPrototype proto)
    {
        if (_compiledEffects.TryGetValue(proto.ID, out var compiled))
            return compiled;

        compiled = new CompiledParticleEffect(proto);
        _compiledEffects.Add(proto.ID, compiled);
        return compiled;
    }

    /// <summary>Видимая область карты с запасом на край и поворот её камеры.</summary>
    public readonly record struct ParticleView(MapId MapId, Box2Rotated Bounds, float EyeAngle);
}
