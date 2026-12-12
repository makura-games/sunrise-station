using System.Numerics;
using Content.Shared._Sunrise.Particles;
using Content.Shared._Sunrise.Particles.Events;
using Content.Shared._Sunrise.Particles.Prototypes;
using Content.Shared._Sunrise.Particles.Systems;
using Robust.Shared.Map;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.Server._Sunrise.Particles;

/// <summary>
/// Рассылает ближайшим клиентам просьбы проиграть одноразовый оркестр частиц.
/// </summary>
public sealed partial class ParticleOrchestraSystem : SharedParticleOrchestraSystem
{
    [Dependency] private SharedTransformSystem _transform = default!;

    public override void PlayPredicted(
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
        Vector2 spawnOffset = default)
    {
        EntityUid? sourceEntity = TerminatingOrDeleted(source) ? null : source;
        MapCoordinates resolved;
        if (coordinates is { } exact)
            resolved = exact;
        else if (sourceEntity is { } existing)
            resolved = _transform.GetMapCoordinates(existing);
        else
            return;

        // Пользователь не исключается: проиграл ли его клиент эффект, решает сам клиент по PredictedBy.
        PlayAt(
            orchestra,
            resolved,
            sourceEntity,
            target,
            movement,
            colorOverride,
            intensity,
            colorSource,
            fallbackColor,
            spawnOffset,
            predictedBy: user);
    }

    /// <summary>
    /// Проигрывает одноразовый оркестр на сущности для игроков, в чьей зоне видимости она находится.
    /// </summary>
    /// <param name="recipients">Получатели вместо игроков в PVS.</param>
    public void Play(
        ProtoId<ParticleOrchestraPrototype> orchestra,
        EntityUid source,
        EntityUid? target = null,
        Vector2 movement = default,
        Color? colorOverride = null,
        float intensity = 1f,
        ParticleVisualColorSource colorSource = ParticleVisualColorSource.None,
        Color? fallbackColor = null,
        Vector2 spawnOffset = default,
        Filter? recipients = null)
    {
        if (TerminatingOrDeleted(source))
            return;

        PlayAt(
            orchestra,
            _transform.GetMapCoordinates(source),
            source,
            target,
            movement,
            colorOverride,
            intensity,
            colorSource,
            fallbackColor,
            spawnOffset,
            recipients);
    }

    /// <summary>
    /// Проигрывает одноразовый оркестр в точке карты; источник и цель остаются контекстом для слоёв.
    /// </summary>
    /// <param name="recipients">Получатели вместо игроков в PVS.</param>
    /// <param name="predictedBy">Игрок, чей клиент мог проиграть оркестр предсказанием и пропустит эту копию.</param>
    public void PlayAt(
        ProtoId<ParticleOrchestraPrototype> orchestra,
        MapCoordinates coordinates,
        EntityUid? source = null,
        EntityUid? target = null,
        Vector2 movement = default,
        Color? colorOverride = null,
        float intensity = 1f,
        ParticleVisualColorSource colorSource = ParticleVisualColorSource.None,
        Color? fallbackColor = null,
        Vector2 spawnOffset = default,
        Filter? recipients = null,
        EntityUid? predictedBy = null)
    {
        if (!CanPlayOneShot(orchestra))
            return;

        var message = new PlayParticleOrchestraEvent(
            orchestra,
            coordinates,
            GetNetEntity(Exists(source) ? source : null),
            GetNetEntity(Exists(target) ? target : null),
            movement,
            colorOverride,
            intensity,
            colorSource,
            fallbackColor,
            spawnOffset,
            GetNetEntity(Exists(predictedBy) ? predictedBy : null));

        RaiseNetworkEvent(message, recipients ?? Filter.Pvs(coordinates));
    }
}
