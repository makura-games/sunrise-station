using Content.Shared._Sunrise.Particles;
using Content.Shared.Anomaly.Components;
using Robust.Client.GameObjects;

namespace Content.Client._Sunrise.Particles;

/// <summary>
/// Передаёт оркестрам аномалии её тяжесть и цвет света.
/// </summary>
public sealed partial class AnomalyParticleSystem : EntitySystem
{
    [Dependency] private ParticleOrchestraSystem _orchestra = default!;
    [Dependency] private EntityQuery<AnomalyComponent> _anomalyQuery = default!;
    [Dependency] private EntityQuery<PointLightComponent> _lightQuery = default!;

    // Фоновая интенсивность растёт с тяжестью аномалии от базовой до базовой плюс прибавка.
    private const float AmbientBaseMultiplier = 1.3f;
    private const float AmbientSeverityBonus = 0.45f;

    // Импульс усиливается тяжестью и силой импульса в ограниченных пределах.
    private const float PulseSeverityBonus = 0.45f;
    private const float MinPulsePower = 0.5f;
    private const float MaxPulsePower = 1.75f;
    private const float MinPulseMultiplier = 0.9f;
    private const float MaxPulseMultiplier = 1.55f;

    private readonly Dictionary<EntityUid, ActiveParticleOrchestra> _active = [];

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<AnomalyParticleVisualsComponent, ComponentStartup>(OnStartup);
        SubscribeLocalEvent<AnomalyParticleVisualsComponent, ComponentShutdown>(OnShutdown);
        SubscribeLocalEvent<AnomalyParticleVisualsComponent, AnomalySeverityChangedEvent>(OnSeverityChanged);
        SubscribeLocalEvent<AnomalyParticleVisualsComponent, AnomalyPulseEvent>(OnPulse);
        SubscribeLocalEvent<AnomalyParticleVisualsComponent, AnomalySupercriticalEvent>(OnSupercritical);
    }

    public override void Shutdown()
    {
        base.Shutdown();

        foreach (var orchestra in _active.Values)
            _orchestra.Stop(orchestra);

        _active.Clear();
    }

    private void OnStartup(Entity<AnomalyParticleVisualsComponent> ent, ref ComponentStartup args)
    {
        StopOrchestra(ent);

        if (!ent.Comp.Enabled)
            return;

        var severity = _anomalyQuery.CompOrNull(ent)?.Severity ?? 0f;
        var orchestra = _orchestra.Start(
            new ParticleOrchestraSpecifier(ent.Comp.AmbientOrchestra)
            {
                ColorOverride = GetTint(ent),
                Intensity = GetAmbientIntensity(severity, ent.Comp),
            },
            ent);
        if (orchestra != null)
            _active[ent] = orchestra;
    }

    private void OnShutdown(Entity<AnomalyParticleVisualsComponent> ent, ref ComponentShutdown args)
    {
        StopOrchestra(ent);
    }

    private void OnSeverityChanged(Entity<AnomalyParticleVisualsComponent> ent, ref AnomalySeverityChangedEvent args)
    {
        if (_active.TryGetValue(ent, out var orchestra))
            _orchestra.UpdateIntensity(orchestra, GetAmbientIntensity(args.Severity, ent.Comp));
    }

    private void OnPulse(Entity<AnomalyParticleVisualsComponent> ent, ref AnomalyPulseEvent args)
    {
        var power = Math.Clamp(args.PowerModifier, MinPulsePower, MaxPulsePower);
        var multiplier = Math.Clamp(
            1f + args.Severity * PulseSeverityBonus * power,
            MinPulseMultiplier,
            MaxPulseMultiplier);
        PlayPulse(ent, ent.Comp.PulseIntensity * multiplier);
    }

    private void OnSupercritical(Entity<AnomalyParticleVisualsComponent> ent, ref AnomalySupercriticalEvent args)
    {
        PlayPulse(ent, ent.Comp.PulseIntensity * ent.Comp.SupercriticalIntensityMultiplier);
    }

    private void PlayPulse(Entity<AnomalyParticleVisualsComponent> ent, float intensity)
    {
        if (!ent.Comp.Enabled)
            return;

        _orchestra.Play(
            new ParticleOrchestraSpecifier(ent.Comp.PulseOrchestra)
            {
                ColorOverride = GetTint(ent),
                Intensity = intensity,
            },
            ent);
    }

    private Color? GetTint(Entity<AnomalyParticleVisualsComponent> ent)
    {
        if (!ent.Comp.TintFromPointLight)
            return null;

        return _lightQuery.TryComp(ent, out var light)
            ? ParticleColorHelper.EnsureVisible(light.Color)
            : Color.MediumPurple;
    }

    private static float GetAmbientIntensity(float severity, AnomalyParticleVisualsComponent visuals)
        => visuals.AmbientIntensity * (AmbientBaseMultiplier + Math.Clamp(severity, 0f, 1f) * AmbientSeverityBonus);

    private void StopOrchestra(EntityUid uid)
    {
        if (_active.Remove(uid, out var orchestra))
            _orchestra.Stop(orchestra);
    }
}
