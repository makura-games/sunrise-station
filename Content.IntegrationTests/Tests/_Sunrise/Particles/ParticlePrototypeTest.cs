using System.Collections.Generic;
using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server._Sunrise.Particles;
using Content.Shared._Sunrise.Mech;
using Content.Shared._Sunrise.Particles;
using Content.Shared._Sunrise.Particles.Components;
using Content.Shared._Sunrise.Particles.Prototypes;
using Content.Shared.Damage.Components;
using Content.Shared.Materials;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._Sunrise.Particles;

[TestFixture, TestOf(typeof(ParticleOrchestraValidator))]
public sealed class ParticlePrototypeTest : GameTest
{
    // Оркестры, которые код запускает через Play/PlayPredicted без прототипа-владельца.
    private static readonly ProtoId<ParticleOrchestraPrototype>[] CodeOneShotOrchestras =
    [
        "IngestionCrumbs",
        "PuddleFootstep",
        "EmpDisabledSparks",
        "GibMist",
        "AirlockHackSparks",
        "WeldingCompletion",
    ];

    /// <summary>
    /// Оркестр, запущенный без владельца, никто не остановит, поэтому он обязан завершаться сам.
    /// </summary>
    [Test]
    [RunOnSide(Side.Server)]
    public async Task OneShotOrchestrasTerminateOnTheirOwn()
    {
        var factory = SEntMan.ComponentFactory;
        var oneShots = new Dictionary<ProtoId<ParticleOrchestraPrototype>, string>();

        void Add(ProtoId<ParticleOrchestraPrototype>? orchestra, string source)
        {
            if (orchestra is { } id)
                oneShots.TryAdd(id, source);
        }

        foreach (var orchestra in CodeOneShotOrchestras)
        {
            Add(orchestra, "code");
        }

        foreach (var reaction in SProtoMan.EnumeratePrototypes<ParticleMaterialReactionPrototype>())
        {
            var source = $"material reaction '{reaction.ID}'";
            Add(reaction.KineticImpactOrchestra, source);
            Add(reaction.EnergyImpactOrchestra, source);
            Add(reaction.ElectricalImpactOrchestra, source);
            Add(reaction.DestructionOrchestra, source);
        }

        foreach (var visuals in SProtoMan.EnumeratePrototypes<EmoteParticleVisualsPrototype>())
        {
            Add(visuals.Orchestra, $"emote visuals '{visuals.ID}'");
        }

        foreach (var proto in SProtoMan.EnumeratePrototypes<EntityPrototype>())
        {
            if (proto.Abstract || Pair.IsTestPrototype(proto))
                continue;

            var source = $"entity '{proto.ID}'";

            if (proto.TryComp<ParticleOnTriggerComponent>(out var onTrigger, factory))
            {
                foreach (var specifier in onTrigger.Orchestras)
                {
                    Add(specifier.Orchestra, source);
                }
            }

            if (proto.TryComp<ParticleOnDamageComponent>(out var onDamage, factory))
            {
                Add(onDamage.ImpactOrchestra, source);
                Add(onDamage.DestructionOrchestra, source);
            }

            if (proto.TryComp<AnomalyParticleVisualsComponent>(out var anomaly, factory))
                Add(anomaly.PulseOrchestra, source);

            if (proto.TryComp<EnergySwordParticleVisualsComponent>(out var sword, factory))
            {
                Add(sword.IgnitionOrchestra, source);
                Add(sword.HeatMarkOrchestra, source);
            }

            if (proto.TryComp<MechVulnerableToEMPComponent>(out var mech, factory))
                Add(mech.EmpParticleOrchestra, source);
        }

        using (Assert.EnterMultipleScope())
        {
            foreach (var (orchestra, source) in oneShots.OrderBy(pair => pair.Key.Id))
            {
                Assert.That(ParticleOrchestraValidator.TryValidateOneShot(SProtoMan, orchestra, out var error),
                    Is.True,
                    $"One-shot orchestra '{orchestra}' used by {source} is invalid: {error}");
            }
        }
    }

    /// <summary>
    /// Компонент без явного оркестра попадания бесполезен, если материал сущности не удаётся определить.
    /// </summary>
    [Test]
    [RunOnSide(Side.Server)]
    public async Task ParticleOnDamageResolvesImpactOrchestra()
    {
        var factory = SEntMan.ComponentFactory;
        var system = SEntMan.System<ParticleOnDamageSystem>();

        using (Assert.EnterMultipleScope())
        {
            foreach (var proto in SProtoMan.EnumeratePrototypes<EntityPrototype>())
            {
                if (proto.Abstract || Pair.IsTestPrototype(proto))
                    continue;

                if (!proto.TryComp<ParticleOnDamageComponent>(out var onDamage, factory))
                    continue;

                if (onDamage.ImpactOrchestra != null)
                    continue;

                // Неразрушимые сущности урона не получают, компонент на них просто не срабатывает.
                if (!proto.TryComp<DamageableComponent>(out var damageable, factory))
                    continue;

                proto.TryComp<PhysicalCompositionComponent>(out var composition, factory);

                var reaction = system.ResolveMaterialReaction(onDamage, composition, damageable);
                Assert.That(reaction?.KineticImpactOrchestra,
                    Is.Not.Null,
                    $"Entity prototype '{proto.ID}' has ParticleOnDamage without an impact orchestra and its material " +
                    $"is not covered by any particleMaterialReaction (damage modifier set: '{damageable.DamageModifierSetId}').");
            }
        }
    }
}
