using Content.Client.Parallax.Data;
using Content.Client.Parallax.Managers;
using Content.Shared._Sunrise.Parallax;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Client._Sunrise.Parallax;

/// <summary>
/// Клиентская часть эффектов неба: подгружает слои эффектов, пришедших с сервера,
/// и отдаёт оверлею параллакса список активных эффектов карты с текущим весом.
/// </summary>
public sealed partial class SkyEffectSystem : SharedSkyEffectSystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IParallaxManager _parallax = default!;
    [Dependency] private IPrototypeManager _prototype = default!;
    [Dependency] private EntityQuery<SkyEffectsComponent> _skyEffectsQuery = default!;

    // Ниже этого веса эффект не виден, и рисовать его слои незачем.
    private const float MinVisibleWeight = 0.002f;

    private readonly List<ActiveSkyEffect> _activeEffects = new();

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<SkyEffectsComponent, AfterAutoHandleStateEvent>(OnAfterAutoHandleState);
        SubscribeLocalEvent<PrototypesReloadedEventArgs>(OnPrototypesReloaded);
    }

    private void OnAfterAutoHandleState(Entity<SkyEffectsComponent> ent, ref AfterAutoHandleStateEvent args)
    {
        foreach (var entry in ent.Comp.Effects)
        {
            if (!_prototype.TryIndex(entry.Effect, out var effect) || effect.Parallax is not { } parallax)
                continue;

            if (!_parallax.IsLoaded(parallax))
                _ = _parallax.LoadParallaxByName(parallax);
        }
    }

    private void OnPrototypesReloaded(PrototypesReloadedEventArgs args)
    {
        if (!args.WasModified<ParallaxPrototype>() && !args.WasModified<SkyEffectPrototype>())
            return;

        // Перезагружаем только уже загруженные слои эффектов, остальные подгрузятся при следующем состоянии.
        foreach (var effect in _prototype.EnumeratePrototypes<SkyEffectPrototype>())
        {
            if (effect.Parallax is not { } parallax || !_parallax.IsLoaded(parallax))
                continue;

            _parallax.UnloadParallax(parallax);
            _ = _parallax.LoadParallaxByName(parallax);
        }
    }

    /// <summary>
    /// Возвращает видимые эффекты карты с текущим весом.
    /// Список переиспользуется и действителен только до следующего вызова.
    /// </summary>
    public IReadOnlyList<ActiveSkyEffect> GetActiveEffects(EntityUid map)
    {
        _activeEffects.Clear();
        if (!_skyEffectsQuery.TryComp(map, out var skyEffects) || skyEffects.Effects.Count == 0)
            return _activeEffects;

        var now = _timing.CurTime;
        foreach (var entry in skyEffects.Effects)
        {
            if (!_prototype.TryIndex(entry.Effect, out var effect))
                continue;

            var weight = GetWeight(entry, effect, now);
            if (weight > MinVisibleWeight)
            {
                var elapsed = (float) (now - entry.Start).TotalSeconds;
                var duration = entry.End is { } end ? (float) (end - entry.Start).TotalSeconds : 0f;
                AddActiveEffect(new ActiveSkyEffect(effect, weight, elapsed, duration, entry.Id));
            }
        }

        return _activeEffects;
    }

    /// <summary>
    /// Добавляет эффект в список кадра. У одного прототипа эффекта общие слои и шейдер, поэтому
    /// два запуска одного эффекта нельзя нарисовать с разными параметрами: второй перезаписал бы
    /// время первого, и уже идущая сверхновая началась бы заново. Из дублей остаётся самый заметный,
    /// а при равном весе — запущенный раньше.
    /// </summary>
    private void AddActiveEffect(ActiveSkyEffect added)
    {
        for (var i = 0; i < _activeEffects.Count; i++)
        {
            var existing = _activeEffects[i];
            if (existing.Effect != added.Effect)
                continue;

            var addedIsBetter = added.Weight > existing.Weight + 0.05f ||
                                (MathF.Abs(added.Weight - existing.Weight) <= 0.05f && added.Elapsed > existing.Elapsed);
            if (addedIsBetter)
                _activeEffects[i] = added;

            return;
        }

        _activeEffects.Add(added);
    }

    /// <summary>
    /// Направление на солнце в мире для карты. Известно, только если на карте запускались эффекты неба.
    /// </summary>
    public bool TryGetSunDirection(EntityUid map, out System.Numerics.Vector2 direction)
    {
        direction = default;
        if (!_skyEffectsQuery.TryComp(map, out var skyEffects) || skyEffects.SunAngleTime == TimeSpan.Zero)
            return false;

        direction = GetSunAngle(skyEffects).ToWorldVec();
        return true;
    }

    /// <summary>
    /// Эффект неба, видимый в текущем кадре.
    /// </summary>
    /// <param name="Effect">Прототип эффекта.</param>
    /// <param name="Weight">Вес от 0 до 1 с учётом появления, угасания и пульсации.</param>
    /// <param name="Elapsed">Секунды с запуска эффекта.</param>
    /// <param name="Duration">Длительность эффекта в секундах, ноль — до явной остановки.</param>
    /// <param name="Id">Идентификатор записи, задаёт случайные параметры конкретного запуска.</param>
    public readonly record struct ActiveSkyEffect(
        SkyEffectPrototype Effect,
        float Weight,
        float Elapsed,
        float Duration,
        int Id);
}
