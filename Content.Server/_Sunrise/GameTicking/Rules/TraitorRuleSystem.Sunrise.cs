using System.Text;
using Content.Server.Administration.Logs;
using Content.Server.Preferences.Managers;
using Content.Server.Traitor.Uplink;
using Content.Shared.Database;
using Content.Shared.FixedPoint;
using Content.Shared.PDA;
using Content.Shared.Preferences;
using Content.Shared.Preferences.Loadouts;
using Content.Shared.Roles.Components;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

// ReSharper disable once CheckNamespace
namespace Content.Server.GameTicking.Rules;

public sealed partial class TraitorRuleSystem
{
    [Dependency] private IServerPreferencesManager _sunrisePrefs = default!;
    [Dependency] private IAdminLogManager _adminLogger = default!;

    private static readonly ProtoId<RoleLoadoutPrototype> TraitorRoleLoadoutId = "AntagTraitor";
    private static readonly ProtoId<RoleLoadoutPrototype> TraitorSleeperRoleLoadoutId = "AntagTraitorSleeper";
    private static readonly EntProtoId TraitorSleeperMindRoleId = "MindRoleTraitorSleeper";
    private static readonly ProtoId<LoadoutGroupPrototype> TraitorUplinkGroupId = "SunriseTraitorUplinkCarrier";
    private static readonly ProtoId<LoadoutPrototype> LoadoutUplinkHeadsetId = "SunriseTraitorUplinkHeadset";
    private static readonly ProtoId<LoadoutPrototype> LoadoutUplinkImplantId = "SunriseTraitorUplinkImplant";
    private static readonly ProtoId<LoadoutPrototype> LoadoutUplinkRandomId = "SunriseTraitorUplinkRandom";
    private static readonly FixedPoint2 ImplantUplinkPenalty = 2;

    private UplinkSystem.TraitorUplinkCarrier GetSelectedUplinkCarrier(EntityUid traitor, EntityUid mindId)
    {
        if (!TryComp<ActorComponent>(traitor, out var actor))
            return UplinkSystem.TraitorUplinkCarrier.Pda;

        if (_sunrisePrefs.GetPreferences(actor.PlayerSession.UserId).SelectedCharacter is not HumanoidCharacterProfile profile)
            return UplinkSystem.TraitorUplinkCarrier.Pda;

        var isSleeper = _roleSystem.MindHasRole<TraitorRoleComponent>(mindId, out var traitorRole)
            && traitorRole is not null
            && Prototype(traitorRole.Value.Owner)?.ID == TraitorSleeperMindRoleId.Id;

        var targetLoadoutId = isSleeper ? TraitorSleeperRoleLoadoutId : TraitorRoleLoadoutId;

        if (!profile.Loadouts.TryGetValue(targetLoadoutId, out var roleLoadout))
            return UplinkSystem.TraitorUplinkCarrier.Pda;

        if (!roleLoadout.SelectedLoadouts.TryGetValue(TraitorUplinkGroupId, out var selected) || selected.Count == 0)
            return UplinkSystem.TraitorUplinkCarrier.Pda;

        var selectedId = selected[0].Prototype;

        if (selectedId == LoadoutUplinkHeadsetId)
            return UplinkSystem.TraitorUplinkCarrier.Headset;

        if (selectedId == LoadoutUplinkImplantId)
            return UplinkSystem.TraitorUplinkCarrier.Implant;

        if (selectedId == LoadoutUplinkRandomId)
            return UplinkSystem.TraitorUplinkCarrier.Random;

        return UplinkSystem.TraitorUplinkCarrier.Pda;
    }

    private (Note[]?, string?, string) RequestSunriseUplink(EntityUid traitor, EntityUid mindId, FixedPoint2 startingBalance, string briefing)
    {
        var carrier = GetSelectedUplinkCarrier(traitor, mindId);
        if (carrier == UplinkSystem.TraitorUplinkCarrier.Implant)
        {
            startingBalance = startingBalance < ImplantUplinkPenalty
                ? 0
                : startingBalance - ImplantUplinkPenalty;
        }

        var (uplinked, headsetCodephrase) = _uplink.AddSunriseTraitorUplink(
            traitor,
            startingBalance,
            carrier,
            out var code,
            giveDiscounts: true);

        if (headsetCodephrase != null)
        {
            briefing += "\n" + Loc.GetString("traitor-role-uplink-headset-short", ("phrase", headsetCodephrase));
            return (null, headsetCodephrase, briefing);
        }

        if (code != null && uplinked == AddUplinkResult.Pda)
        {
            briefing = string.Format("{0}\n{1}",
                briefing,
                Loc.GetString("traitor-role-uplink-code-short", ("code", string.Join("-", code).Replace("sharp", "#"))));
            return (code, null, briefing);
        }

        if (uplinked == AddUplinkResult.Implant)
        {
            briefing += "\n" + Loc.GetString("traitor-role-uplink-implant-short");
        }
        else
        {
            Log.Error($"MakeTraitor failed on {ToPrettyString(traitor)} - No uplink could be added");
        }

        return (null, null, briefing);
    }

    private string GenerateSunriseBriefing(
        EntityUid traitor,
        string[]? codewords,
        Note[]? uplinkCode,
        string? headsetCodephrase,
        string? objectiveIssuer = null)
    {
        var issuerName = objectiveIssuer ?? Loc.GetString("objective-issuer-unknown");
        _adminLogger.Add(
            LogType.AntagSelection,
            LogImpact.Medium,
            $"{ToPrettyString(traitor):player} стал агентом Синдиката от корпорации: {issuerName}");

        var sb = new StringBuilder();
        sb.AppendLine(Loc.GetString("traitor-role-greeting", ("corporation", issuerName)));
        if (codewords != null)
            sb.AppendLine(Loc.GetString("traitor-role-codewords", ("codewords", string.Join(", ", codewords))));

        if (headsetCodephrase != null)
            sb.AppendLine(Loc.GetString("traitor-role-uplink-headset", ("phrase", headsetCodephrase)));
        else if (uplinkCode != null)
            sb.AppendLine(Loc.GetString("traitor-role-uplink-code", ("code", string.Join("-", uplinkCode).Replace("sharp", "#"))));
        else
            sb.AppendLine(Loc.GetString("traitor-role-uplink-implant"));

        return sb.ToString();
    }
}
