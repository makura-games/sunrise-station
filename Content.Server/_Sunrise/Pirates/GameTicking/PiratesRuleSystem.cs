using System.Linq;
using Content.Server.Antag;
using Content.Server.Antag.Components;
using Content.Server.Cargo.Components;
using Content.Server.GameTicking;
using Content.Server.GameTicking.Rules;
using Content.Server.RandomMetadata;
using Content.Server.Roles;
using Content.Server.Salvage.JobBoard;
using Content.Server.Station.Systems;
using Content.Shared._Sunrise.Pirate;
using Content.Shared.Antag;
using Content.Shared.Cargo.Components;
using Content.Shared.Clothing;
using Content.Shared.Dataset;
using Content.Shared.GameTicking.Components;
using Content.Shared.Preferences.Loadouts;
using Content.Shared.Roles;
using Content.Shared.Station.Components;
using Robust.Server.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.Server._Sunrise.Pirates.GameTicking;

public sealed partial class PiratesRuleSystem : GameRuleSystem<PiratesRuleComponent>
{
    [Dependency] private AntagSelectionSystem _antag = default!;
    [Dependency] private LoadoutSystem _loadout = default!;
    [Dependency] private MetaDataSystem _meta = default!;
    [Dependency] private RandomMetadataSystem _randomMetadata = default!;
    [Dependency] private SalvageJobBoardSystem _salvageJobs = default!;
    [Dependency] private StationSystem _station = default!;
    [Dependency] private TransformSystem _transform = default!;

    private const int DeepSpaceOnlineThreshold = 50;
    private const int ScrapperOnlineThreshold = 80;
    private const string PirateCaptainMindRole = "MindRolePirateCaptain";
    private const string PirateCaptainNameFormat = "name-format-pirate-captain";
    private const string PirateCrewNameFormat = "name-format-pirate-crew";

    private static readonly ProtoId<LocalizedDatasetPrototype> PirateFirstNameDataset = "NamesDeathCommandoFirst";
    private static readonly ProtoId<LocalizedDatasetPrototype> PirateLastNameDataset = "NamesDeathCommandoLast";

    private static readonly List<ProtoId<LocalizedDatasetPrototype>> PirateNameSegments = [PirateFirstNameDataset, PirateLastNameDataset];
    private static readonly List<ProtoId<RoleLoadoutPrototype>> PirateRoleLoadout = ["RoleSurvivalEVA"];

    private static readonly List<ProtoId<StartingGearPrototype>> ScoonerCrewGear =
    [
        "SunrisePirateScoonerAltA",
        "SunrisePirateScoonerAltB",
        "SunrisePirateScoonerAltC",
        "SunrisePirateScoonerAltD"
    ];

    private static readonly List<ProtoId<StartingGearPrototype>> DeepSpaceCrewGear =
    [
        "SunrisePirateDeepSpaceAltA",
        "SunrisePirateDeepSpaceAltB",
        "SunrisePirateDeepSpaceAltC",
        "SunrisePirateDeepSpaceAltD"
    ];

    private static readonly List<ProtoId<StartingGearPrototype>> ScrapperCrewGear =
    [
        "SunrisePirateScrapperAltA",
        "SunrisePirateScrapperAltB",
        "SunrisePirateScrapperAltC",
        "SunrisePirateScrapperAltD"
    ];

    private static readonly List<ProtoId<StartingGearPrototype>> ScoonerCaptainGear = ["SunrisePirateCaptainScooner"];

    private static readonly List<ProtoId<StartingGearPrototype>> DeepSpaceCaptainGear =
    [
        "SunrisePirateCaptainDeepSpace",
        "SunrisePirateCaptainDeepSpaceAltB"
    ];

    private static readonly List<ProtoId<StartingGearPrototype>> ScrapperCaptainGear =
    [
        "SunrisePirateCaptainScrapper",
        "SunrisePirateCaptainScrapperAltB"
    ];

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<PiratesRuleComponent, AfterAntagEntitySelectedEvent>(OnAfterAntagEntitySelected);
        SubscribeLocalEvent<PiratesRuleComponent, RuleLoadedGridsEvent>(OnRuleLoadedGrids);
        SubscribeLocalEvent<PirateRoleComponent, GetBriefingEvent>(OnGetBriefing);
        SubscribeLocalEvent<PirateStationComponent, BankBalanceUpdatedEvent>(OnBalanceUpdated);
    }

    protected override void AppendRoundEndText(EntityUid uid,
        PiratesRuleComponent component,
        GameRuleComponent gameRule,
        ref RoundEndTextAppendEvent args)
    {
        args.AddLine(Loc.GetString("pirates-existing"));
        args.AddLine(Loc.GetString("pirates-earned-spesos", ("money", component.TotalMoneyCollected)));
        args.AddLine(Loc.GetString("pirates-spent-spesos", ("money", component.TotalMoneySpent)));

        if (TryComp<SalvageJobsDataComponent>(component.AssociatedStation, out var jobs))
        {
            var rank = _salvageJobs.GetRank((component.AssociatedStation, jobs));
            args.AddLine(Loc.GetString("pirates-final-rank", ("rank", Loc.GetString(rank.Title))));
        }

        args.AddLine(Loc.GetString("pirate-list-start"));

        var antags = _antag.GetAntagIdentifiers(uid);
        foreach (var (_, sessionData, name) in antags)
        {
            args.AddLine(Loc.GetString("pirate-list-name-user", ("name", name), ("user", sessionData.UserName)));
        }
    }

    private void OnGetBriefing(Entity<PirateRoleComponent> role, ref GetBriefingEvent args)
    {
        args.Append(Loc.GetString("pirate-briefing"));

        var query = EntityQueryEnumerator<PirateBaseComponent, TransformComponent>();
        while (query.MoveNext(out var baseUid, out _, out var xform))
        {
            if (xform.MapID == Robust.Shared.Map.MapId.Nullspace)
                continue;

            var coordinates = _transform.GetMapCoordinates(baseUid, xform).Position;
            args.Append(Loc.GetString("pirate-cove-coordinates",
                ("x", (int) MathF.Round(coordinates.X)),
                ("y", (int) MathF.Round(coordinates.Y))));
            break;
        }
    }

    private void OnAfterAntagEntitySelected(Entity<PiratesRuleComponent> ent, ref AfterAntagEntitySelectedEvent args)
    {
        var playerCount = _antag.GetActivePlayers().Count();
        var isCaptain = HasMindRole(args.Def, PirateCaptainMindRole);

        _loadout.Equip(args.EntityUid, GetGear(playerCount, isCaptain), PirateRoleLoadout);

        var name = GenerateRandomPirateName(isCaptain);
        _meta.SetEntityName(args.EntityUid, name, MetaData(args.EntityUid));

    }

    private void OnRuleLoadedGrids(Entity<PiratesRuleComponent> ent, ref RuleLoadedGridsEvent args)
    {
        foreach (var grid in args.Grids)
        {
            if (!TryComp<PirateBaseComponent>(grid, out var pirateBase))
                continue;

            pirateBase.AssociatedRule = ent.Owner;
            Dirty(grid, pirateBase);

            if (ent.Comp.AssociatedStation == EntityUid.Invalid)
                ent.Comp.AssociatedStation = _station.InitializeNewStation(ent.Comp.StationConfig, [grid]);
            if (TryComp<PirateStationComponent>(ent.Comp.AssociatedStation, out var pirateStation))
            {
                pirateStation.AssociatedRule = GetNetEntity(ent.Owner);
                Dirty(ent.Comp.AssociatedStation, pirateStation);
            }

            if (TryComp<StationBankAccountComponent>(ent.Comp.AssociatedStation, out var bank))
                ent.Comp.LastBalance = bank.Accounts.ToDictionary();

            EnsureComp<TradeStationComponent>(grid);
        }
    }

    private void OnBalanceUpdated(Entity<PirateStationComponent> ent, ref BankBalanceUpdatedEvent args)
    {
        if (ent.Comp.AssociatedRule is not { } netRule)
            return;

        var ruleUid = GetEntity(netRule);
        if (!TryComp<PiratesRuleComponent>(ruleUid, out var rule) ||
            rule.AssociatedStation != ent.Owner)
            return;

        var moneyEarned = 0;
        foreach (var (account, balance) in args.Balance)
        {
            if (!rule.LastBalance.TryGetValue(account, out var lastBalance))
                continue;

            var transaction = balance - lastBalance;
            if (transaction > 0)
                moneyEarned += transaction;
            else
                rule.TotalMoneySpent -= transaction;
        }

        rule.LastBalance = args.Balance.ToDictionary();
        rule.TotalMoneyCollected += moneyEarned;
    }

    private static List<ProtoId<StartingGearPrototype>> GetGear(int playerCount, bool isCaptain)
    {
        if (playerCount >= ScrapperOnlineThreshold)
            return isCaptain ? ScrapperCaptainGear : ScrapperCrewGear;

        if (playerCount >= DeepSpaceOnlineThreshold)
            return isCaptain ? DeepSpaceCaptainGear : DeepSpaceCrewGear;

        return isCaptain ? ScoonerCaptainGear : ScoonerCrewGear;
    }

    private string GenerateRandomPirateName(bool isCaptain)
    {
        var loc = isCaptain
            ? PirateCaptainNameFormat
            : PirateCrewNameFormat;

        return _randomMetadata.GetRandomFromSegments(PirateNameSegments, loc);
    }

    private static bool HasMindRole(AntagSpecifierPrototype def, string roleId)
    {
        if (def.MindRoles == null)
            return false;

        foreach (var role in def.MindRoles)
        {
            if (role.Id == roleId)
                return true;
        }

        return false;
    }
}
