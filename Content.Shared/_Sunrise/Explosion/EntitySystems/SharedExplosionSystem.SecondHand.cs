using Content.Shared.Explosion.Components;

#pragma warning disable IDE0130
namespace Content.Shared.Explosion.EntitySystems;

public abstract partial class SharedExplosionSystem
{
    /// <summary>
    /// Sets randomized explosion yield values for a Sunrise defect without exposing the fields globally.
    /// </summary>
    public void SetExplosiveYield(Entity<ExplosiveComponent> explosive, float totalIntensity, float maxIntensity)
    {
        explosive.Comp.TotalIntensity = totalIntensity;
        explosive.Comp.MaxIntensity = maxIntensity;
    }
}
