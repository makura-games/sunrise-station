using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Shared._Sunrise.Particles;
using Content.Shared._Sunrise.Particles.Components;
using Content.Shared._Sunrise.Particles.Prototypes;
using Content.Shared._Sunrise.Particles.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._Sunrise.Particles;

[TestFixture, TestOf(typeof(ParticleOrchestraValidator))]
public sealed class ParticleOnTriggerPrototypeTest : GameTest
{
    private const string TriggerPrototypeId = "SunriseTestParticleTrigger";

    [TestPrototypes]
    private const string Prototypes = $$"""
        - type: particleEffect
          id: SunriseTestParticleBurst
          sprite: { sprite: _Sunrise/Particles/generic.rsi, state: dot }
          burst: true
          maxCount: 1
          spreadAngle: 0
          speedVariance: 0

        - type: particleEffect
          id: SunriseTestParticlePersistent
          sprite: { sprite: _Sunrise/Particles/generic.rsi, state: dot }
          priority: Decorative
          emissionRate: 1

        - type: particleEffect
          id: SunriseTestParticleChain
          parent: SunriseTestParticleBurst
          subEmitterOnSpawn: SunriseTestParticleBurst
          subEmitterOnDeath: SunriseTestParticleBurst

        - type: particleEffect
          id: SunriseTestParticlePersistentChild
          parent: SunriseTestParticleBurst
          subEmitterOnDeath: SunriseTestParticlePersistent

        - type: particleEffect
          id: SunriseTestParticleCycleA
          parent: SunriseTestParticleBurst
          subEmitterOnSpawn: SunriseTestParticleCycleB

        - type: particleEffect
          id: SunriseTestParticleCycleB
          parent: SunriseTestParticleBurst
          subEmitterOnDeath: SunriseTestParticleCycleA

        - type: particleEffect
          id: SunriseTestParticleDeepA
          parent: SunriseTestParticleBurst
          subEmitterOnDeath: SunriseTestParticleDeepB

        - type: particleEffect
          id: SunriseTestParticleDeepB
          parent: SunriseTestParticleBurst
          subEmitterOnDeath: SunriseTestParticleDeepC

        - type: particleEffect
          id: SunriseTestParticleDeepC
          parent: SunriseTestParticleBurst
          subEmitterOnDeath: SunriseTestParticleDeepD

        - type: particleEffect
          id: SunriseTestParticleDeepD
          parent: SunriseTestParticleBurst
          subEmitterOnDeath: SunriseTestParticleBurst

        - type: particleOrchestra
          id: SunriseTestParticleOneShot
          layers:
          - effect: SunriseTestParticleChain

        - type: particleOrchestra
          id: SunriseTestParticleManaged
          layers:
          - effect: SunriseTestParticlePersistent

        - type: entity
          id: {{TriggerPrototypeId}}
          components:
          - type: ParticleOnTrigger
            orchestras:
            - orchestra: SunriseTestParticleOneShot
              intensity: 0
            - orchestra: SunriseTestParticleOneShot
        """;

    /// <summary>Триггер пропускает нулевую интенсивность и принимает следующий запуск с общим дочерним эффектом.</summary>
    [Test]
    [RunOnSide(Side.Server)]
    public void TriggerAcceptsOnlyPlayableSpecifiers()
    {
        var prototype = SProtoMan.Index<EntityPrototype>(TriggerPrototypeId);
        Assert.That(prototype.TryComp<ParticleOnTriggerComponent>(out var trigger, SEntMan.ComponentFactory), Is.True);
        Assert.That(trigger.Orchestras, Has.Count.EqualTo(2));

        var system = SEntMan.System<SharedParticleOrchestraSystem>();
        Assert.That(system.CanPlayOneShot(trigger.Orchestras[0]), Is.False);
        Assert.That(system.CanPlayOneShot(trigger.Orchestras[1]), Is.True);
    }

    /// <summary>Постоянный эффект допустим как корень управляемого оркестра, но требует явной остановки.</summary>
    [Test]
    [RunOnSide(Side.Server)]
    public void PersistentRootRequiresManagedOrchestra()
    {
        Assert.That(ParticleOrchestraValidator.TryValidateSubEmitters(
            SProtoMan, "SunriseTestParticlePersistent", out _), Is.True);
        Assert.That(ParticleOrchestraValidator.TryValidateOneShot(
            SProtoMan, "SunriseTestParticleManaged", out var error), Is.False);
        Assert.That(error, Does.Contain("persistent"));
    }

    /// <summary>Проверяются обе ветки графа дочерних эффектов, включая переходы между ними.</summary>
    [TestCase("SunriseTestParticleCycleA", "cyclic")]
    [TestCase("SunriseTestParticlePersistentChild", "persistent")]
    [TestCase("SunriseTestParticleDeepA", "deeper")]
    [RunOnSide(Side.Server)]
    public void InvalidSubEmitterChainIsRejected(string effect, string reason)
    {
        Assert.That(ParticleOrchestraValidator.TryValidateSubEmitters(SProtoMan, effect, out var error), Is.False);
        Assert.That(error, Does.Contain(reason));
    }

    /// <summary>
    /// Оркестр, запущенный триггером, никто не остановит, поэтому он обязан завершаться сам.
    /// </summary>
    [Test]
    [RunOnSide(Side.Server)]
    public void TriggeredOrchestrasTerminateOnTheirOwn()
    {
        var factory = SEntMan.ComponentFactory;
        var entities = SProtoMan.EnumeratePrototypes<EntityPrototype>()
            .Where(proto => !proto.Abstract && !Pair.IsTestPrototype(proto));

        using (Assert.EnterMultipleScope())
        {
            foreach (var proto in entities)
            {
                if (!proto.TryComp<ParticleOnTriggerComponent>(out var onTrigger, factory))
                    continue;

                foreach (var specifier in onTrigger.Orchestras)
                {
                    Assert.That(
                        ParticleOrchestraValidator.TryValidateOneShot(SProtoMan, specifier.Orchestra, out var error),
                        Is.True,
                        $"Orchestra '{specifier.Orchestra}' of entity prototype '{proto.ID}' is invalid: {error}");
                }
            }
        }
    }

    /// <summary>
    /// Дочерний эмиттер порождается на каждую частицу, поэтому обязан завершаться сам.
    /// </summary>
    [Test]
    [RunOnSide(Side.Server)]
    public void SubEmitterChainsAreFinite()
    {
        using (Assert.EnterMultipleScope())
        {
            foreach (var effect in SProtoMan.EnumeratePrototypes<ParticleEffectPrototype>())
            {
                if (Pair.IsTestPrototype(effect))
                    continue;

                Assert.That(
                    ParticleOrchestraValidator.TryValidateSubEmitters(SProtoMan, effect.ID, out var error),
                    Is.True,
                    $"Sub-emitters of particle effect '{effect.ID}' are invalid: {error}");
            }
        }
    }
}
