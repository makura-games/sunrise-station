using System.Numerics;
using Content.Shared._Sunrise.Particles;
using Content.Shared._Sunrise.Particles.Prototypes;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.Shared._Sunrise.Particles.Systems;

/// <summary>
/// Общая точка запуска одноразовых оркестров частиц из предсказываемого кода.
/// </summary>
public abstract partial class SharedParticleOrchestraSystem : EntitySystem
{
    [Dependency] private IPrototypeManager _prototype = default!;

    private readonly Dictionary<ProtoId<ParticleOrchestraPrototype>, bool> _oneShotCache = [];

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<PrototypesReloadedEventArgs>(OnPrototypesReloaded);
    }

    /// <summary>
    /// Проигрывает одноразовый оркестр с предсказанием: клиент <paramref name="user"/> рисует его сам,
    /// остальным игрокам в PVS его рассылает сервер.
    /// </summary>
    /// <param name="orchestra">Прототип оркестра, который завершается сам.</param>
    /// <param name="source">Сущность, к которой привязаны якоря и слои оркестра.</param>
    /// <param name="user">Игрок, предсказавший действие. <c>null</c> — эффект рассылается всем с сервера.</param>
    /// <param name="target">Вторая сущность для направленных слоёв и выборки цвета.</param>
    /// <param name="movement">Направление движения или удара в мировых координатах.</param>
    /// <param name="colorOverride">Оттенок, умножаемый на цвета слоёв.</param>
    /// <param name="intensity">Общий множитель интенсивности слоёв.</param>
    /// <param name="coordinates">Точная позиция эффекта. По умолчанию — позиция <paramref name="source"/>.</param>
    /// <param name="colorSource">Источник оттенка, вычисляемого на клиенте.</param>
    /// <param name="fallbackColor">Оттенок, если <paramref name="colorSource"/> не удалось получить.</param>
    /// <param name="spawnOffset">Общее смещение слоёв в мировых координатах.</param>
    public abstract void PlayPredicted(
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
        Vector2 spawnOffset = default);

    /// <inheritdoc cref="PlayPredicted(ProtoId{ParticleOrchestraPrototype},EntityUid,EntityUid?,EntityUid?,Vector2,Color?,float,MapCoordinates?,ParticleVisualColorSource,Color?,Vector2)"/>
    public void PlayPredicted(
        ParticleOrchestraSpecifier specifier,
        EntityUid source,
        EntityUid? user,
        EntityUid? target = null,
        Vector2 movement = default,
        MapCoordinates? coordinates = null)
    {
        PlayPredicted(
            specifier.Orchestra,
            source,
            user,
            target,
            movement,
            specifier.ColorOverride,
            specifier.Intensity,
            coordinates,
            specifier.ColorSource,
            specifier.FallbackColor,
            specifier.SpawnOffset);
    }

    /// <summary>
    /// Проверяет, что оркестр завершится без внешней остановки и подходит для одноразового запуска.
    /// </summary>
    public bool CanPlayOneShot(ProtoId<ParticleOrchestraPrototype> orchestra)
    {
        if (_oneShotCache.TryGetValue(orchestra, out var valid))
            return valid;

        valid = ParticleOrchestraValidator.TryValidateOneShot(_prototype, orchestra, out var error);
        _oneShotCache.Add(orchestra, valid);
        if (!valid)
            Log.Error($"Particle orchestra '{orchestra}' cannot be played as one-shot: {error}");

        return valid;
    }

    // Подписка одна на систему, поэтому наследники переопределяют метод, а не подписываются сами.
    protected virtual void OnPrototypesReloaded(PrototypesReloadedEventArgs args)
    {
        if (args.WasModified<ParticleOrchestraPrototype>() || args.WasModified<ParticleEffectPrototype>())
            _oneShotCache.Clear();
    }
}
