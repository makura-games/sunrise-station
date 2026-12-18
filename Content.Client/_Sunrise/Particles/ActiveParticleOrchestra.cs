using System.Numerics;
using Content.Shared._Sunrise.Particles;
using Content.Shared._Sunrise.Particles.Prototypes;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.Client._Sunrise.Particles;

/// <summary>
/// Запущенный оркестр, которым управляет его владелец: группа эмиттеров одного вызова
/// <see cref="ParticleOrchestraSystem.Start(ParticleOrchestraSpecifier,EntityUid,EntityUid?,Vector2,ParticleRuntimeOverrides?,Vector2)"/>.
/// </summary>
public sealed class ActiveParticleOrchestra
{
    /// <summary>Оркестр остановлен и больше не обновляется.</summary>
    public bool IsStopped { get; internal set; }

    internal readonly ProtoId<ParticleOrchestraPrototype> Orchestra;
    internal readonly List<ActiveParticleOrchestraEmitter> Emitters = [];
    internal readonly ActiveParticleOrchestraContext Context;

    internal ActiveParticleOrchestra(ProtoId<ParticleOrchestraPrototype> orchestra, ActiveParticleOrchestraContext context)
    {
        Orchestra = orchestra;
        Context = context;
    }
}

internal sealed class ActiveParticleOrchestraContext(
    MapCoordinates coordinates,
    EntityUid? source,
    EntityUid? target,
    Vector2 movement,
    Color? colorOverride,
    float intensity,
    ParticleRuntimeOverrides? runtimeOverrides,
    Vector2 spawnOffset)
{
    public readonly MapCoordinates Coordinates = coordinates;
    public readonly EntityUid? Source = source;
    public readonly EntityUid? Target = target;
    public readonly Vector2 Movement = movement;
    public Color? ColorOverride = colorOverride;
    public float Intensity = intensity;
    public ParticleRuntimeOverrides? RuntimeOverrides = runtimeOverrides;
    public Vector2 SpawnOffset = spawnOffset;
    public Vector2? TargetPosition;
}

internal sealed class ActiveParticleOrchestraEmitter(
    ActiveEmitter emitter,
    ParticleOrchestraLayerData layer)
{
    public readonly ActiveEmitter Emitter = emitter;
    public readonly ParticleOrchestraLayerData Layer = layer;
}
