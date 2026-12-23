using System.Numerics;
using Content.Shared._Sunrise.Particles;
using Content.Shared._Sunrise.Particles.Events;
using Content.Shared._Sunrise.Particles.Systems;
using Robust.Shared.Map;
using Robust.Shared.Player;
using Robust.Shared.Timing;

namespace Content.Server._Sunrise.Particles;

/// <summary>
/// Рассылает ближайшим клиентам просьбы проиграть одноразовый оркестр частиц.
/// </summary>
public sealed partial class ParticleOrchestraSystem : SharedParticleOrchestraSystem
{
    [Dependency] private IGameTiming _timing = default!;

    protected override void PlayPredictedResolved(
        ParticleOrchestraSpecifier specifier,
        MapCoordinates coordinates,
        EntityUid? source,
        EntityUid? user,
        EntityUid? target,
        Vector2 movement,
        int predictionKey)
    {
        SendOrchestra(specifier, coordinates, source, target, movement, null, user, predictionKey);
    }

    /// <summary>
    /// Проигрывает одноразовый оркестр на сущности для игроков, в чьей зоне видимости она находится.
    /// </summary>
    /// <param name="recipients">Получатели вместо игроков в PVS.</param>
    public void Play(
        ParticleOrchestraSpecifier specifier,
        EntityUid source,
        EntityUid? target = null,
        Vector2 movement = default,
        Filter? recipients = null)
    {
        if (TerminatingOrDeleted(source))
            return;

        PlayAt(specifier, TransformSystem.GetMapCoordinates(source), source, target, movement, recipients);
    }

    /// <summary>
    /// Проигрывает одноразовый оркестр в точке карты; источник и цель остаются контекстом для слоёв.
    /// </summary>
    /// <param name="recipients">Получатели вместо игроков в PVS.</param>
    public void PlayAt(
        ParticleOrchestraSpecifier specifier,
        MapCoordinates coordinates,
        EntityUid? source = null,
        EntityUid? target = null,
        Vector2 movement = default,
        Filter? recipients = null)
    {
        if (CanPlayOneShot(specifier))
            SendOrchestra(specifier, coordinates, source, target, movement, recipients, predictedBy: null, predictionKey: 0);
    }

    private void SendOrchestra(
        ParticleOrchestraSpecifier specifier,
        MapCoordinates coordinates,
        EntityUid? source,
        EntityUid? target,
        Vector2 movement,
        Filter? recipients,
        EntityUid? predictedBy,
        int predictionKey)
    {
        // Серверный триггер может указать игрока, даже если его клиент ничего не предсказывал.
        var message = new PlayParticleOrchestraEvent(
            specifier,
            coordinates,
            GetNetEntity(Exists(source) ? source : null),
            GetNetEntity(Exists(target) ? target : null),
            movement,
            GetNetEntity(Exists(predictedBy) ? predictedBy : null),
            _timing.CurTick,
            predictionKey);

        RaiseNetworkEvent(message, recipients ?? Filter.Pvs(coordinates));
    }
}
