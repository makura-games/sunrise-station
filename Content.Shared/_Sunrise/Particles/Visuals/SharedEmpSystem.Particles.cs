using Content.Shared._Sunrise.Particles;
using Content.Shared._Sunrise.Particles.Prototypes;
using Content.Shared._Sunrise.Particles.Systems;
using Robust.Shared.Prototypes;

#pragma warning disable IDE0130 // Пространство имён совпадает с расширяемым классом
namespace Content.Shared.Emp;

public abstract partial class SharedEmpSystem
{
    [Dependency] private SharedParticleOrchestraSystem _sharedParticleOrchestra = default!;

    protected static readonly ProtoId<ParticleOrchestraPrototype> EmpDisabledParticleOrchestra = "EmpDisabledSparks";

    private void PlayEmpParticles(EntityUid target)
    {
        _sharedParticleOrchestra.PlayPredicted(new ParticleOrchestraSpecifier(EmpDisabledParticleOrchestra), target, null);
    }
}
