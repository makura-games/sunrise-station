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
                _activeEffects.Add(new ActiveSkyEffect(effect, weight));
        }

        return _activeEffects;
    }

    /// <summary>
    /// Эффект неба, видимый в текущем кадре.
    /// </summary>
    /// <param name="Effect">Прототип эффекта.</param>
    /// <param name="Weight">Вес от 0 до 1 с учётом появления, угасания и пульсации.</param>
    public readonly record struct ActiveSkyEffect(SkyEffectPrototype Effect, float Weight);
}
