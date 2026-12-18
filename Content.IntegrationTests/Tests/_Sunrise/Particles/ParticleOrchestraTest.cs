using System.Numerics;
using Content.Client._Sunrise.Particles;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.IntegrationTests.Tests.Interaction;
using Content.Shared._Sunrise.Particles;
using Content.Shared._Sunrise.Particles.Events;
using Content.Shared._Sunrise.SunriseCCVars;
using Robust.Client.GameObjects;
using Robust.Shared.Map;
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
        var instance = _orchestra.Start("SunriseTestParticleDelayed", CPlayer);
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
        var instance = _orchestra.Start("SunriseTestParticleManaged", CPlayer);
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
        var instance = _orchestra.StartAt("SunriseTestParticleDelayed", new MapCoordinates(Vector2.Zero, MapId));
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
        var instance = _orchestra.Start("SunriseTestParticleOffsets", CPlayer, runtimeOverrides: overrides);
        _orchestra.UpdateSpawnOffset(instance, 3 * Vector2.UnitX);
        _orchestra.FrameUpdate(0.5f);

        Assert.That(_particles.Emitters, Has.Count.EqualTo(2));
        Assert.That(_particles.Emitters[0].VisualAnchorOffset, Is.EqualTo(6 * Vector2.UnitX));
        Assert.That(_particles.Emitters[1].SpawnOffset, Is.EqualTo(6 * Vector2.UnitX));

        _orchestra.UpdateRuntime(instance, new ParticleRuntimeOverrides { SpawnOffset = Vector2.UnitX });
        Assert.That(_particles.Emitters[0].VisualAnchorOffset, Is.EqualTo(5 * Vector2.UnitX));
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
            _orchestra.PlayAt("SunriseTestParticleCriticalOrchestra", coordinates);

        Assert.That(_particles.Emitters, Has.Count.EqualTo(512));
        Assert.That(_particles.Emitters[^1].Particles, Has.Count.EqualTo(1));
    }
}
