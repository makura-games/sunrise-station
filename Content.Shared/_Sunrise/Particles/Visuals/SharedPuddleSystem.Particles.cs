using Content.Shared._Sunrise.Particles;
using Content.Shared._Sunrise.Particles.Prototypes;
using Content.Shared._Sunrise.Particles.Systems;
using Content.Shared.Chemistry.Components;
using Robust.Shared.Prototypes;

#pragma warning disable IDE0130 // Пространство имён совпадает с расширяемым классом
namespace Content.Shared.Fluids;

public abstract partial class SharedPuddleSystem
{
    [Dependency] private SharedParticleOrchestraSystem _particleOrchestra = default!;

    private static readonly ProtoId<ParticleOrchestraPrototype> PuddleFootstepOrchestra = "PuddleFootstep";

    /// <summary>
    /// Поднимает брызги цвета лужи под ногами наступившего.
    /// </summary>
    private void PlayFootstepParticles(EntityUid user, Solution solution)
    {
        _particleOrchestra.PlayPredicted(
            new ParticleOrchestraSpecifier(PuddleFootstepOrchestra)
            {
                ColorOverride = solution.GetColor(ProtoMan),
            },
            user,
            user);
    }
}
