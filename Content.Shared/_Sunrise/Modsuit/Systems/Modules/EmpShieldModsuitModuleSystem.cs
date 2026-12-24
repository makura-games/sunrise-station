using Content.Shared._Sunrise.Modsuit.Components.Modules;
using Content.Shared.Emp;

namespace Content.Shared._Sunrise.Modsuit.Systems.Modules;

/// <summary>
/// Гасит ЭМИ, направленный на костюм или его содержимое.
/// </summary>
public sealed partial class EmpShieldModsuitModuleSystem : EntitySystem
{
    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<EmpShieldModsuitModuleComponent, ModsuitModuleRelayedEvent<EmpAttemptEvent>>(OnEmpAttempt);
    }

    private void OnEmpAttempt(Entity<EmpShieldModsuitModuleComponent> ent, ref ModsuitModuleRelayedEvent<EmpAttemptEvent> args)
    {
        args.Args.Cancelled = true;
    }
}
