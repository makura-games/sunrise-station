using System.Numerics;
using Content.Shared._Sunrise.Particles.Prototypes;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.Shared._Sunrise.Particles.Systems;

/// <summary>
/// Общая точка запуска одноразовых оркестров частиц из предсказываемого кода.
/// </summary>
public abstract partial class SharedParticleOrchestraSystem : EntitySystem
{
    [Dependency] protected SharedTransformSystem TransformSystem = default!;

    protected const float MinimumIntensity = 0.01f;

    private readonly Dictionary<ProtoId<ParticleOrchestraPrototype>, bool> _oneShotCache = [];

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<PrototypesReloadedEventArgs>(OnPrototypesReloaded);
    }

    // Подписка одна на систему, поэтому наследники переопределяют метод, а не подписываются сами.
    protected virtual void OnPrototypesReloaded(PrototypesReloadedEventArgs args)
    {
        if (args.WasModified<ParticleOrchestraPrototype>() || args.WasModified<ParticleEffectPrototype>())
            _oneShotCache.Clear();
    }

    /// <summary>
    /// Проигрывает одноразовый оркестр с предсказанием. Сервер отправляет событие всем игрокам в PVS,
    /// а предсказавший клиент пропускает совпавшую копию.
    /// </summary>
    /// <param name="specifier">Настройки одного запуска.</param>
    /// <param name="source">Сущность, к которой привязаны якоря и слои оркестра.</param>
    /// <param name="user">Игрок, предсказывающий действие. При <c>null</c> эффект запускает только сервер.</param>
    /// <param name="target">Вторая сущность для направленных слоёв и выборки цвета.</param>
    /// <param name="movement">Направление движения или удара в мировых координатах.</param>
    /// <param name="coordinates">Точная позиция эффекта. По умолчанию используется позиция источника.</param>
    /// <param name="predictionKey">Различает запуски одного оркестра от одного источника в одном тике.</param>
    /// <returns>Принят ли запуск, независимо от настроек графики конкретного клиента.</returns>
    public bool PlayPredicted(
        ParticleOrchestraSpecifier specifier,
        EntityUid source,
        EntityUid? user,
        EntityUid? target = null,
        Vector2 movement = default,
        MapCoordinates? coordinates = null,
        int predictionKey = 0)
    {
        if (!CanPlayOneShot(specifier))
            return false;

        EntityUid? sourceEntity = TerminatingOrDeleted(source) ? null : source;
        if (coordinates == null && sourceEntity is { } existing)
            coordinates = TransformSystem.GetMapCoordinates(existing);

        if (coordinates is not { } resolved)
            return false;

        PlayPredictedResolved(specifier, resolved, sourceEntity, user, target, movement, predictionKey);
        return true;
    }

    /// <summary>
    /// Запускает оркестр с предсказанием по идентификатору и параметрам, заданным в коде.
    /// </summary>
    public bool PlayPredicted(
        ProtoId<ParticleOrchestraPrototype> orchestra,
        EntityUid source,
        EntityUid? user,
        EntityUid? target = null,
        Vector2 movement = default,
        Color? colorOverride = null,
        float intensity = 1f,
        MapCoordinates? coordinates = null,
        ParticleVisualColorSource colorSource = ParticleVisualColorSource.None,
        Color? fallbackColor = null,
        Vector2 spawnOffset = default,
        int predictionKey = 0)
    {
        var specifier = CreateSpecifier(orchestra, colorOverride, intensity, colorSource, fallbackColor, spawnOffset);
        return PlayPredicted(specifier, source, user, target, movement, coordinates, predictionKey);
    }

    /// <summary>
    /// Воспроизводит эффект на предсказывающем клиенте или рассылает серверное событие.
    /// </summary>
    protected abstract void PlayPredictedResolved(
        ParticleOrchestraSpecifier specifier,
        MapCoordinates coordinates,
        EntityUid? source,
        EntityUid? user,
        EntityUid? target,
        Vector2 movement,
        int predictionKey);

    /// <summary>
    /// Проверяет интенсивность до отправки события и до регистрации предсказания.
    /// </summary>
    public bool CanPlayOneShot(ParticleOrchestraSpecifier specifier)
    {
        return float.IsFinite(specifier.Intensity) &&
               specifier.Intensity >= MinimumIntensity &&
               CanPlayOneShot(specifier.Orchestra);
    }

    /// <summary>
    /// Проверяет, что оркестр завершится без внешней остановки и подходит для одноразового запуска.
    /// </summary>
    public bool CanPlayOneShot(ProtoId<ParticleOrchestraPrototype> orchestra)
    {
        if (_oneShotCache.TryGetValue(orchestra, out var valid))
            return valid;

        valid = ParticleOrchestraValidator.TryValidateOneShot(ProtoMan, orchestra, out var error);
        _oneShotCache.Add(orchestra, valid);
        if (!valid)
            Log.Error($"Particle orchestra '{orchestra}' cannot be played as one-shot: {error}");

        return valid;
    }

    /// <summary>Собирает настройки для перегрузок, принимающих отдельные параметры запуска.</summary>
    protected static ParticleOrchestraSpecifier CreateSpecifier(
        ProtoId<ParticleOrchestraPrototype> orchestra,
        Color? colorOverride,
        float intensity,
        ParticleVisualColorSource colorSource,
        Color? fallbackColor,
        Vector2 spawnOffset)
    {
        return new ParticleOrchestraSpecifier
        {
            Orchestra = orchestra,
            ColorOverride = colorOverride,
            Intensity = intensity,
            ColorSource = colorSource,
            FallbackColor = fallbackColor,
            SpawnOffset = spawnOffset,
        };
    }
}
