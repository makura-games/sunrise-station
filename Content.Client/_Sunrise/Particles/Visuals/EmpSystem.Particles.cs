using Content.Client._Sunrise.Particles;
using Content.Shared._Sunrise.Particles;

#pragma warning disable IDE0130 // Пространство имён совпадает с расширяемым классом
namespace Content.Client.Emp;

public sealed partial class EmpSystem
{
    [Dependency] private ParticleOrchestraSystem _particleOrchestra = default!;

    private void PlayDisabledParticles(EntityUid target)
    {
        _particleOrchestra.Play(new ParticleOrchestraSpecifier(EmpDisabledParticleOrchestra), target);
    }
}
