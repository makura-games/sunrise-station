using System.Globalization;
using System.Linq;
using Content.Shared.CCVar;
using Robust.Shared;
using Robust.Shared.Configuration;
using Robust.Shared.Input;
using SunriseSettingsCVars = Content.Shared._Sunrise.SunriseCCVars.SunriseCCVars;

namespace Content.Shared._Sunrise.Options;

/// <summary>
/// Ограничивает число значений метрики. Числа группируются по верхней границе интервала,
/// строки вне известного списка передаются только как custom.
/// </summary>
public sealed class SettingsMetricDefinition
{
    private static readonly double[] NumericBounds =
    [
        -1, 0, 0.1, 0.2, 0.3, 0.4, 0.5, 0.6, 0.7, 0.8, 0.9,
        1, 1.1, 1.2, 1.25, 1.3, 1.4, 1.5, 1.6, 1.7, 1.75, 1.8, 1.9, 2,
        3, 4, 5, 10, 20, 30, 60, 90, 120, 144, 165, 240, 360, 500, 1080, 1920, 2560, 3840, 8192,
    ];

    private static readonly string[] KnownStrings =
    [
        "Random", "Art", "Animation", "Parallax", "pixel", "minimal",
        "nearest", "bilinear", "Default", "Separated", "Combined",
    ];

    private static readonly string[] HudThemes =
    [
        "SS14AshenTheme", "SS14ClockworkTheme", "SS14DefaultTheme", "SS14MedicalTheme", "SS14MinimalistTheme", "SS14OperativeTheme",
        "SS14PlasmafireTheme", "SS14PrototypeTheme", "SS14RetroTheme", "SS14SlimecoreTheme", "SS14XenoTheme",
    ];

    private static readonly string[] LobbyArts =
    [
        "Random", "ArnoldIntelligence", "BarLife", "BeerSlime", "ClownSpider", "Deadsquad",
        "DeathNettle", "Engineer", "EngineersChill", "FleshAnom", "GiftAnomaly", "GrayTide",
        "GutsGuts", "IntoSpace", "LizardBar", "Lofi", "MimesInTechs", "NukieDudes",
        "NukieWar", "NukiesHere", "Prostchitalsanogde", "RedAlertMed", "RegularShift", "Reunion",
        "Singulord", "SingulordCage", "StarBow14", "SunriseNfBingGuss", "SunriseNfHandsomeKiller", "SunriseNfJaniGang",
        "SunriseNfParamedicRash", "SunriseNfRebirth", "SunriseNfSecRun", "SunriseNfTheSecStealers", "SunriseNfXeeenoooossss", "SunriseStarlightAgainstTheXeno",
        "SunriseStarlightAiderThief", "SunriseStarlightBlackFeathers", "SunriseStarlightBombDefusalBorg", "SunriseStarlightClownChoices", "SunriseStarlightDispace", "SunriseStarlightHopDeskSimulator",
        "SunriseStarlightIpcSaster", "SunriseStarlightKatieVsSyndie", "SunriseStarlightLingKiller", "SunriseStarlightNoGalCom", "SunriseStarlightPositivity", "SunriseStarlightRevClown",
        "SunriseStarlightSecurityShowdown", "SunriseStarlightTheMidRoundAntagsBane", "SunriseStarlightTritfireDragon", "SunriseStarlightTurncoats", "SunriseStarlightYouAreNotFunny", "SunriseWizardsBehonker",
        "SunriseWizardsBlueprint", "SunriseWizardsDoomed", "SunriseWizardsInvisibleWall", "SunriseWizardsJaniShootout", "SunriseWizardsJustAWeekAway", "SunriseWizardsPharmacy",
        "SunriseWizardsSkellyVsTheRev", "SunriseWizardsSsxiv", "SunriseWizardsSusstation", "SunriseWizardsWarden", "TajarmaParty", "TeslaLoose",
        "TeslaLoose2", "XenoAttack",
    ];

    private static readonly string[] LobbyAnimations =
    [
        "Random", "Bar", "Billy", "BlackHole", "BlackHole2", "BlackHoleIsland",
        "BladeRunner", "Boats", "Earth", "Eclipse", "EvangelionElevator", "EveningBridge",
        "EveningSun", "EveningSun2", "EveningSun3", "EveningSun4", "EveningSun5", "EveningSun6",
        "EveningSun7", "EveningSun8", "EveningWindow", "Frieren", "Graveyard", "GutsVsGriffit",
        "HomerStarfall", "IslandEvening", "Jungle", "Kvazar", "Lain", "Monolith",
        "Nebula", "NeonSity", "NightMoon", "RedSkull", "Sky", "SpaceDesert",
        "SpaceGirl", "SpaceStarts", "SunnyCity", "SunnyPtl", "SunnyPtl2",
    ];

    private static readonly string[] LobbyParallaxes =
    [
        "Random", "Angle", "Aspid", "AsteroidParallax", "Avrite", "Bagel",
        "Box", "Core", "Default", "Delta", "Earth", "FastSpace",
        "Kettle", "Lighthouse", "MirStation", "Outpost", "Pebble", "PilgrimAiur",
        "Purple", "ShipwreckedTurbulence", "SillyIsland", "SunriseMilkyWayDisk", "SunriseMilkyWayEarth", "Tortuga",
        "Train",
    ];

    public readonly string Name;
    public readonly CVarDef? CVar;
    public readonly BoundKeyFunction? KeyFunction;
    public readonly string[] Labels;
    private readonly string[] _strings = [];

    public SettingsMetricDefinition(CVarDef cvar)
    {
        Name = cvar.Name;
        CVar = cvar;
        switch (cvar.DefaultValue)
        {
            case bool:
                Labels = ["unknown", "false", "true"];
                break;
            case string defaultValue:
                // Перечисления админки определены только на клиенте. Порядок проверяет интеграционный тест.
                string[] choices = cvar switch
                {
                    _ when cvar == CCVars.AdminOverlayAntagFormat => ["Binary", "Roletype", "Subtype"],
                    _ when cvar == CCVars.AdminOverlaySymbolStyle || cvar == CCVars.AdminPlayerTabSymbolSetting =>
                        ["Off", "Basic", "Specific"],
                    _ when cvar == CCVars.AdminPlayerTabColorSetting => ["Off", "Character", "Roletype", "Both"],
                    _ when cvar == CCVars.AdminPlayerTabRoleSetting => ["RoleType", "Subtype", "RoleTypeSubtype", "SubtypeRoleType"],
                    _ when cvar == CCVars.UILayout => ["Default", "Separated"],
                    _ when cvar == CCVars.ChatHighlightsColor => [],
                    _ when cvar == CVars.InterfaceTheme => HudThemes,
                    _ when cvar == SunriseSettingsCVars.LobbyArt => LobbyArts,
                    _ when cvar == SunriseSettingsCVars.LobbyAnimation => LobbyAnimations,
                    _ when cvar == SunriseSettingsCVars.LobbyParallax => LobbyParallaxes,
                    _ => KnownStrings,
                };
                _strings = new[] { defaultValue }.Concat(choices).Distinct().ToArray();
                Labels = new[] { "unknown", "custom" }
                    .Concat(_strings.Select(value => value.Length == 0 ? "default" : value))
                    .ToArray();
                break;
            case Enum enumValue:
                _strings = Enum.GetNames(enumValue.GetType());
                Labels = new[] { "unknown" }.Concat(_strings).ToArray();
                break;
            default:
                Labels = new[] { "unknown" }
                    .Concat(NumericBounds.Select(bound => "up_to_" + bound.ToString(CultureInfo.InvariantCulture)))
                    .Append("above_8192")
                    .ToArray();
                break;
        }
    }

    public SettingsMetricDefinition(BoundKeyFunction function)
    {
        Name = "input.binding." + function.FunctionName;
        KeyFunction = function;
        Labels = SettingsKeyBindingEncoding.Labels;
    }

    public byte Encode(object? value)
    {
        if (value is bool boolean)
            return boolean ? (byte)2 : (byte)1;

        if (value is string text)
        {
            var index = Array.IndexOf(_strings, text);
            return index < 0 ? (byte)1 : (byte)(index + 2);
        }

        if (value is Enum enumValue)
        {
            var index = Array.IndexOf(_strings, enumValue.ToString());
            return index < 0 ? (byte)0 : (byte)(index + 1);
        }

        if (value is not (int or long or ushort or float or double))
            return 0;

        var number = value switch
        {
            int integer => integer,
            long integer => integer,
            ushort integer => integer,
            float floating => floating,
            double floating => floating,
            _ => double.NaN,
        };
        if (!double.IsFinite(number))
            return 0;

        for (var i = 0; i < NumericBounds.Length; i++)
        {
            // Допуск компенсирует представление десятичных долей в float.
            if (number <= NumericBounds[i] + 0.00001)
                return (byte)(i + 1);
        }

        return (byte)(NumericBounds.Length + 1);
    }
}
