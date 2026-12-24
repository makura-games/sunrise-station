using System.Numerics;
using Content.Client._Sunrise.Particles;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.IntegrationTests.Tests.Interaction;
using Content.Shared._Sunrise.Particles;
using Content.Shared._Sunrise.Particles.Events;
using Content.Shared._Sunrise.SunriseCCVars;
using Robust.Client.GameObjects;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests._Sunrise.Particles;

[TestFixture, TestOf(typeof(ParticleOrchestraSystem))]
public sealed class ParticleOrchestraTest : InteractionTest
{
    [SidedDependency(Side.Client)] private readonly ParticleOrchestraSystem _orchestra = default!;
    [SidedDependency(Side.Client)] private readonly ParticleSystem _particles = default!;

    [TestPrototypes]
    private const string Prototypes = """
        - type: particleEffect
          id: SunriseTestParticleCritical
          parent: SunriseTestParticleBurst
          priority: Critical

        - type: particleOrchestra
          id: SunriseTestParticleCriticalOrchestra
          layers:
          - effect: SunriseTestParticleCritical
            minimumQuality: Low

        - type: particleOrchestra
          id: SunriseTestParticleDelayed
          layers:
          - effect: SunriseTestParticlePersistent
          - effect: SunriseTestParticleBurst
            delay: 0.5

        - type: particleOrchestra
          id: SunriseTestParticleOffsets
          layers:
          - effect: SunriseTestParticlePersistent
            anchor: Body
            offset: 1,0
          - effect: SunriseTestParticlePersistent
            attach: false
            offset: 1,0
            delay: 0.5

        - type: particleOrchestra
          id: SunriseTestParticleDirected
          layers:
          - effect: SunriseTestParticlePersistent
            direction: SourceToTarget
        """;

    protected override async Task TearDown()
    {
        await Client.WaitPost(() => _particles.KillAll());
        await base.TearDown();
    }

    /// <summary>Серверная копия с другим ключом не должна поглощать локальное предсказание.</summary>
    [Test]
    [RunOnSide(Side.Client)]
    public void OnlyMatchingPredictionIsConsumed()
    {
        var specifier = new ParticleOrchestraSpecifier { Orchestra = "SunriseTestParticleCriticalOrchestra" };
        var coordinates = new MapCoordinates(Vector2.Zero, MapId);
        var tick = CTiming.CurTick;
        _orchestra.PlayPredicted(specifier, CPlayer, CPlayer, coordinates: coordinates, predictionKey: 1);
        Assert.That(_particles.Emitters, Has.Count.EqualTo(1));

        var client = (IClientEntityManager) CEntMan;
        client.DispatchReceivedNetworkMsg(new PlayParticleOrchestraEvent(
            specifier, coordinates, Player, null, default, Player, tick, 0));
        Assert.That(_particles.Emitters, Has.Count.EqualTo(2));

        client.DispatchReceivedNetworkMsg(new PlayParticleOrchestraEvent(
            specifier, coordinates, Player, null, default, Player, tick, 1));
        Assert.That(_particles.Emitters, Has.Count.EqualTo(2));
    }

    /// <summary>Поздняя копия предсказанного эффекта не должна отменять аварийную очистку.</summary>
    [Test]
    public async Task LatePredictionAfterPanicDoesNotRestartEffect()
    {
        var specifier = new ParticleOrchestraSpecifier { Orchestra = "SunriseTestParticleCriticalOrchestra" };
        var coordinates = new MapCoordinates(Vector2.Zero, MapId);
        GameTick tick = default;
        await Client.WaitPost(() =>
        {
            tick = CTiming.CurTick;
            _orchestra.PlayPredicted(specifier, CPlayer, CPlayer, coordinates: coordinates);
        });
        await Client.WaitAssertion(() => Assert.That(_particles.Emitters, Has.Count.EqualTo(1)));
        await Client.WaitPost(() => _particles.KillAll());

        // Прежняя запись истекала через две секунды.
        await Pair.RunSeconds(2.1f);
        await Client.WaitPost(() =>
        {
            _orchestra.FrameUpdate(0f);
            ((IClientEntityManager) CEntMan).DispatchReceivedNetworkMsg(new PlayParticleOrchestraEvent(
                specifier, coordinates, Player, null, default, Player, tick, 0));
        });
        await Client.WaitAssertion(() => Assert.That(_particles.Emitters, Is.Empty));
    }

    /// <summary>После аварийной остановки не срабатывают ни очередь, ни восстановление.</summary>
    [Test]
    [RunOnSide(Side.Client)]
    public void PanicCancelsDelayedAndPersistentLayers()
    {
        var instance = _orchestra.Start(new("SunriseTestParticleDelayed"), CPlayer);
        Assert.That(_particles.Emitters, Has.Count.EqualTo(1));
        _particles.KillAll();
        _orchestra.FrameUpdate(1.1f);

        Assert.That(instance.IsStopped, Is.True);
        Assert.That(_particles.Emitters, Is.Empty);
    }

    /// <summary>Изменение длительности переключает восстановление уже работающего оркестра.</summary>
    [Test]
    [RunOnSide(Side.Client)]
    public void RuntimeDurationControlsRestoration()
    {
        var instance = _orchestra.Start(new("SunriseTestParticleManaged"), CPlayer);
        _orchestra.UpdateRuntime(instance, new ParticleRuntimeOverrides { Duration = TimeSpan.FromSeconds(0.1) });
        _particles.FrameUpdate(0.2f);
        _orchestra.FrameUpdate(1f);
        Assert.That(_particles.Emitters, Is.Empty);

        _orchestra.UpdateRuntime(instance, new ParticleRuntimeOverrides { Duration = TimeSpan.Zero });
        _orchestra.FrameUpdate(1f);
        Assert.That(_particles.Emitters, Has.Count.EqualTo(1));
    }

    /// <summary>Прицеливание применяется до выпуска частиц отложенного всплеска.</summary>
    [Test]
    [RunOnSide(Side.Client)]
    public void DelayedBurstUsesTargetOnFirstEmission()
    {
        var instance = _orchestra.StartAt(new("SunriseTestParticleDelayed"), new MapCoordinates(Vector2.Zero, MapId));
        _orchestra.UpdateTargetPosition(instance, Vector2.UnitX);
        _orchestra.FrameUpdate(0.5f);

        Assert.That(_particles.Emitters, Has.Count.EqualTo(2));
        var burst = _particles.Emitters[1];
        Assert.That(burst.Particles, Has.Count.EqualTo(1));
        Assert.That(burst.Particles[0].Velocity.X, Is.EqualTo(1f).Within(0.0001f));
        Assert.That(burst.Particles[0].Velocity.Y, Is.EqualTo(0f).Within(0.0001f));
    }

    /// <summary>Изменение смещения сохраняет вклады слоя и вызова с якорем и без него.</summary>
    [Test]
    [RunOnSide(Side.Client)]
    public void RuntimeOffsetKeepsLayerAndOrchestraOffsets()
    {
        var overrides = new ParticleRuntimeOverrides { SpawnOffset = 2 * Vector2.UnitX };
        var instance = _orchestra.Start(new("SunriseTestParticleOffsets"), CPlayer, runtimeOverrides: overrides);
        _orchestra.UpdateSpawnOffset(instance, 3 * Vector2.UnitX);
        _orchestra.FrameUpdate(0.5f);

        Assert.That(_particles.Emitters, Has.Count.EqualTo(2));
        Assert.That(_particles.Emitters[0].BaseSpawnOffset, Is.EqualTo(6 * Vector2.UnitX));
        Assert.That(_particles.Emitters[1].SpawnOffset, Is.EqualTo(6 * Vector2.UnitX));

        _orchestra.UpdateRuntime(instance, new ParticleRuntimeOverrides { SpawnOffset = Vector2.UnitX });
        Assert.That(_particles.Emitters[0].BaseSpawnOffset, Is.EqualTo(5 * Vector2.UnitX));
        Assert.That(_particles.Emitters[1].SpawnOffset, Is.EqualTo(5 * Vector2.UnitX));
    }

    /// <summary>Спящая косметика оставляет место критичным слоям даже при выключенных частицах.</summary>
    [Test]
    [RunOnSide(Side.Client)]
    [EnsureCVar(Side.Client, typeof(SunriseCCVars), nameof(SunriseCCVars.ParticleQuality), (int)ParticleQualityLevel.Off)]
    public void CriticalLayerKeepsReservedSlotsWhenQualityIsOff()
    {
        var coordinates = new MapCoordinates(Vector2.Zero, MapId);
        for (var i = 0; i < 512; i++)
            _particles.SpawnEffect("SunriseTestParticlePersistent", coordinates);

        Assert.That(_particles.Emitters, Has.Count.EqualTo(504));
        for (var i = 0; i < 8; i++)
            _orchestra.PlayAt(new("SunriseTestParticleCriticalOrchestra"), coordinates);

        Assert.That(_particles.Emitters, Has.Count.EqualTo(512));
        Assert.That(_particles.Emitters[^1].Particles, Has.Count.EqualTo(1));
    }

    /// <summary>Эмиттер ушедшей из PVS сущности освобождает слот и создаётся заново, когда она вернётся.</summary>
    [Test]
    [RunOnSide(Side.Client)]
    public void DetachedSourceReleasesEmitterUntilReturn()
    {
        var transform = CEntMan.System<SharedTransformSystem>();
        var coordinates = new MapCoordinates(Vector2.Zero, MapId);
        var source = CEntMan.SpawnEntity(null, coordinates);
        _orchestra.Start(new("SunriseTestParticleManaged"), source);
        Assert.That(_particles.Emitters, Has.Count.EqualTo(1));

        transform.DetachEntity(source, CEntMan.GetComponent<TransformComponent>(source));
        _orchestra.FrameUpdate(1f);
        _particles.FrameUpdate(0f);
        Assert.That(_particles.Emitters, Is.Empty);

        transform.SetMapCoordinates(source, coordinates);
        _orchestra.FrameUpdate(1f);
        Assert.That(_particles.Emitters, Has.Count.EqualTo(1));
        CEntMan.DeleteEntity(source);
    }

    /// <summary>Постоянный слой поворачивается вслед за целью, а не держит направление запуска.</summary>
    [Test]
    [RunOnSide(Side.Client)]
    public void PersistentLayerFollowsTargetDirection()
    {
        var transform = CEntMan.System<SharedTransformSystem>();
        var source = CEntMan.SpawnEntity(null, new MapCoordinates(Vector2.Zero, MapId));
        var target = CEntMan.SpawnEntity(null, new MapCoordinates(Vector2.UnitX, MapId));
        _orchestra.Start(new("SunriseTestParticleDirected"), source, target);
        Assert.That(_particles.Emitters[0].EmitDirection, Is.EqualTo(Vector2.UnitX));

        transform.SetMapCoordinates(target, new MapCoordinates(Vector2.UnitY, MapId));
        _orchestra.FrameUpdate(0f);
        Assert.That(_particles.Emitters[0].EmitDirection, Is.EqualTo(Vector2.UnitY));

        CEntMan.DeleteEntity(source);
        CEntMan.DeleteEntity(target);
    }

    /// <summary>Эмиттер за краем основного экрана работает, если его видно в дополнительном вьюпорте.</summary>
    [Test]
    [RunOnSide(Side.Client)]
    [EnsureCVar(Side.Client, typeof(SunriseCCVars), nameof(SunriseCCVars.ParticleQuality), (int)ParticleQualityLevel.High)]
    public void DrawnViewSimulatesDistantEmitter()
    {
        var emitter = _particles.SpawnEffect("SunriseTestParticlePersistent", DistantCoordinates);
        _particles.FrameUpdate(8f);
        Assert.That(emitter.Particles, Is.Empty);

        DrawDistantView();
        _particles.FrameUpdate(8f);
        Assert.That(emitter.Particles, Has.Count.EqualTo(8));
    }

    /// <summary>Качество уменьшает темп эмиссии, а не только предел числа частиц.</summary>
    [Test]
    [RunOnSide(Side.Client)]
    [EnsureCVar(Side.Client, typeof(SunriseCCVars), nameof(SunriseCCVars.ParticleQuality), (int)ParticleQualityLevel.Low)]
    public void QualityScalesEmissionRate()
    {
        var emitter = _particles.SpawnEffect("SunriseTestParticlePersistent", DistantCoordinates);
        DrawDistantView();
        _particles.FrameUpdate(8f);
        Assert.That(emitter.Particles, Has.Count.EqualTo(2));
    }

    private MapCoordinates DistantCoordinates => new(new Vector2(500f, 500f), MapId);

    private void DrawDistantView()
    {
        var bounds = new Box2Rotated(Box2.CenteredAround(DistantCoordinates.Position, Vector2.One));
        _particles.AddDrawnView(new ParticleSystem.ParticleView(MapId, bounds, 0f));
    }
}
