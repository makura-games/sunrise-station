using System.Linq;
using Content.Server.Implants;
using Content.Server.Revolutionary.Components;
using Content.Shared.Implants.Components;
using Content.Shared.Mindshield.Components;
using Robust.Shared.Prototypes;

namespace Content.Server.GameTicking.Rules;

public sealed partial class TraitorRuleSystem
{
    // Заменяет настоящий имплант защиты разума у глав-предателей.
    [Dependency] private SubdermalImplantSystem _implants = default!;

    private static readonly EntProtoId CommandFakeMindShield = "SunriseFakeMindShieldImplantCommand";

    private void ReplaceCommandMindShield(EntityUid traitor)
    {
        if (!HasComp<CommandStaffComponent>(traitor) || !TryComp<ImplantedComponent>(traitor, out var implanted))
            return;

        if (!implanted.ImplantContainer.ContainedEntities.Any(HasComp<MindShieldImplantComponent>))
            return;

        if (!ProtoMan.Index(CommandFakeMindShield).TryComp<FakeMindShieldComponent>(out var replacement, EntityManager.ComponentFactory))
            return;

        foreach (var implant in implanted.ImplantContainer.ContainedEntities.ToArray())
        {
            if (!HasComp<MindShieldImplantComponent>(implant)
                && (!TryComp<FakeMindShieldComponent>(implant, out var fake) || fake.ActionTag != replacement.ActionTag))
                continue;

            _implants.ForceRemove((traitor, implanted), implant);
        }

        _implants.AddImplant(traitor, CommandFakeMindShield);
    }
}
