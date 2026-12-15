using System.Linq;
using Content.Server.Implants;
using Content.Server.Revolutionary.Components;
using Content.Shared.Implants.Components;
using Content.Shared.Mindshield.Components;

namespace Content.Server.GameTicking.Rules;

public sealed partial class TraitorRuleSystem
{
    // Заменяет настоящий имплант защиты разума у глав-предателей.
    [Dependency] private SubdermalImplantSystem _implants = default!;

    private void ReplaceCommandMindShield(EntityUid traitor)
    {
        if (!HasComp<CommandStaffComponent>(traitor) || !TryComp<ImplantedComponent>(traitor, out var implanted))
            return;

        var replaced = false;
        foreach (var implant in implanted.ImplantContainer.ContainedEntities.ToArray())
        {
            if (!HasComp<MindShieldImplantComponent>(implant))
                continue;

            _implants.ForceRemove((traitor, implanted), implant);
            replaced = true;
        }

        if (replaced)
            _implants.AddImplant(traitor, "SunriseFakeMindShieldImplantCommand");
    }
}
