using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Shared._Sunrise.Particles;
using Content.Shared._Sunrise.Particles.Components;
using Content.Shared._Sunrise.Particles.Prototypes;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._Sunrise.Particles;

[TestFixture, TestOf(typeof(ParticleOrchestraValidator))]
public sealed class ParticleOnTriggerPrototypeTest : GameTest
{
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
                Assert.That(
                    ParticleOrchestraValidator.TryValidateSubEmitters(SProtoMan, effect.ID, out var error),
                    Is.True,
                    $"Sub-emitters of particle effect '{effect.ID}' are invalid: {error}");
            }
        }
    }
}
