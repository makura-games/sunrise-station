using System.IO;
using System.Linq;
using Content.Shared._Sunrise.SunriseCCVars;
using Content.Shared.Clothing;
using Content.Shared.Humanoid.Prototypes;
using Content.Shared.Preferences;
using Content.Shared.Preferences.Loadouts;
using Robust.Shared.Prototypes;

// ReSharper disable once CheckNamespace
namespace Content.Client.Lobby.UI;

public sealed partial class HumanoidProfileEditor
{
    private IEnumerable<SpeciesPrototype> GetSunriseAvailableSpecies()
    {
        var sponsorPrototypes = _sponsorsMgr?.GetClientPrototypes() ?? [];

        return _prototypeManager.EnumeratePrototypes<SpeciesPrototype>()
            .Where(species =>
            HumanoidCharacterProfile.CanHaveSpecies(species, _sponsorsMgr is not null, sponsorPrototypes));
    }

    private FlavorText.FlavorText CreateSunriseFlavorText()
    {
        return new FlavorText.FlavorText(
            _sponsorsMgr,
            _cfgManager.GetCVar(SunriseCCVars.FlavorTextSponsorOnly),
            _cfgManager.GetCVar(SunriseCCVars.FlavorTextBaseLength));
    }

    private HumanoidCharacterProfile DeserializeSunriseProfile(Stream stream)
    {
        return HumanoidCharacterProfile.FromStream(
            stream,
            _playerManager.LocalSession!,
            GetSunriseSponsorPrototypes());
    }

    private ProtoId<RoleLoadoutPrototype> GetSunriseEffectiveRoleLoadoutPrototype(string jobId)
    {
        return LoadoutSystem.GetEffectiveJobPrototype(jobId, _prototypeManager);
    }

    private string[] GetSunriseSponsorPrototypes()
    {
        return _sponsorsMgr?.GetClientPrototypes().ToArray() ?? [];
    }
}
