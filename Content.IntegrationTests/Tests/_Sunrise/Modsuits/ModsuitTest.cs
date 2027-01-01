#nullable enable
using System.Linq;
using Content.Client._Sunrise.Modsuit.UI;
using Content.Client.HealthAnalyzer.UI;
using Content.Client.Inventory;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server.Polymorph.Systems;
using Content.Shared._Sunrise.Modsuit;
using Content.Shared._Sunrise.Modsuit.Components;
using Content.Shared._Sunrise.Modsuit.Systems;
using Content.Shared.Alert;
using Content.Shared.Damage;
using Content.Shared.Damage.Systems;
using Content.Shared.FixedPoint;
using Content.Shared.Gibbing;
using Content.Shared.Pinpointer;
using Content.Shared.Polymorph;
using Content.Shared.Power.EntitySystems;
using Content.Shared.PowerCell;
using Content.Shared.Slippery;
using Content.Shared.Standing;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._Sunrise.Modsuits;

/// <summary>
/// Проверяет модульный костюм на живом игроке: раскладывание, питание, модули и панель управления.
/// </summary>
[TestOf(typeof(SharedModsuitSystem))]
public sealed class ModsuitTest : ModsuitTestBase
{
    private const string GlovesSlot = "gloves";
    private const string HeadSlot = "head";
    private const string Gloves = "ClothingHandsGlovesColorYellow";
    private const string LockedSuit = "ClothingCommonModsuit";
    private const string ToggleModule = "ModsuitTestModuleToggle";
    private const string ConflictingModule = "ModsuitTestModuleConflicting";
    private const string HeavyModule = "ModsuitTestModuleHeavy";
    private const string ShieldModule = "ModsuitTestModuleShield";
    private const string MapModule = "SunriseModsuitModuleGps";
    private const string StatusModule = "SunriseModsuitModuleStatusReadout";

    private static readonly ProtoId<AlertPrototype> ChargeAlert = "SunriseModsuitCharge";

    [TestPrototypes]
    private const string ModulePrototypes = @"
- type: entity
  parent: SunriseBaseModsuitModule
  id: ModsuitTestModuleToggle
  components:
  - type: ModsuitModule
    moduleType: Toggle
    complexity: 4
    activeDraw: 1
    requiredParts: [ shoes ]
    conflicts: [ SunriseModsuitVisor ]
  - type: ComponentModsuitModule
    wearerComponents:
    - type: NoSlip

- type: entity
  parent: SunriseBaseModsuitModule
  id: ModsuitTestModuleConflicting
  components:
  - type: ModsuitModule
    conflicts: [ SunriseModsuitVisor ]

- type: entity
  parent: SunriseBaseModsuitModule
  id: ModsuitTestModuleHeavy
  components:
  - type: ModsuitModule
    complexity: 7

- type: entity
  parent: SunriseModsuitModuleEnergyShield
  id: ModsuitTestModuleShield
  components:
  - type: ShieldModsuitModule
    rechargeDelay: 1
";

    [SidedDependency(Side.Server)] private readonly DamageableSystem _damageable = null!;
    [SidedDependency(Side.Server)] private readonly GibbingSystem _gibbing = null!;
    [SidedDependency(Side.Server)] private readonly PolymorphSystem _polymorph = null!;
    [SidedDependency(Side.Server)] private readonly PowerCellSystem _powerCell = null!;
    [SidedDependency(Side.Server)] private readonly SharedBatterySystem _battery = null!;
    [SidedDependency(Side.Client)] private readonly AlertsSystem _clientAlerts = null!;

    [Test]
    public async Task Deploy_KeepsWornItemUnderPart()
    {
        var suit = await EquipSuit();
        var gloves = await EquipGloves();

        await ToggleDeploy(suit);

        await Server.WaitAssertion(() =>
        {
            Assert.That(Modsuit.HasMissingParts(suit), Is.False);
            Assert.That(Modsuit.TryGetPart(suit, GlovesSlot, out var part));
            Assert.That(GetWorn(GlovesSlot), Is.EqualTo(part!.Value.Owner));
            Assert.That(part.Value.Comp.OverslotContainer.ContainedEntity, Is.EqualTo(gloves));
        });

        await ToggleDeploy(suit);

        await Server.WaitAssertion(() =>
        {
            Assert.That(Modsuit.HasDeployedParts(suit), Is.False);
            Assert.That(GetWorn(GlovesSlot), Is.EqualTo(gloves));
        });
    }

    [Test]
    public async Task Activate_SealsPartsAndShowsCharge()
    {
        var suit = await EquipSuit();

        await Activate(suit);

        await Server.WaitAssertion(() =>
        {
            Assert.That(Modsuit.GetParts(suit).Count(), Is.EqualTo(suit.Comp.Parts.Count));
            Assert.That(Modsuit.GetParts(suit).All(part => part.Comp is { Deployed: true, Sealed: true }));
            Assert.That(Modsuit.GetTimeLeft(suit), Is.Not.Null, "An active suit must drain its cell.");
        });
        await Client.WaitAssertion(() => Assert.That(_clientAlerts.IsShowingAlert(CPlayer, ChargeAlert)));

        await Server.WaitAssertion(() => Assert.That(Modsuit.TryToggleActive(suit, SPlayer)));
        await WaitForState(suit, ModsuitState.Inactive);

        await Server.WaitAssertion(() =>
        {
            Assert.That(Modsuit.GetParts(suit).All(part => part.Comp is { Deployed: true, Sealed: false }));
            Assert.That(Modsuit.GetTimeLeft(suit), Is.Null, "A switched off suit must not drain its cell.");
        });
        await Client.WaitAssertion(() => Assert.That(_clientAlerts.IsShowingAlert(CPlayer, ChargeAlert), Is.False));
    }

    [Test]
    public async Task EmptyCell_ShutsSuitDown()
    {
        var suit = await EquipSuit();
        await Activate(suit);

        await Server.WaitAssertion(() =>
        {
            Assert.That(Modsuit.TryGetCore(suit, out var core));
            Assert.That(_powerCell.TryGetBatteryFromSlotOrEntity(core!.Value.Owner, out var battery));
            // Заряда остаётся меньше чем на секунду работы, дальше костюм должен разрядиться сам.
            _battery.SetCharge(battery!.Value.AsNullable(), suit.Comp.BaseDraw / 2f);
        });

        await WaitForState(suit, ModsuitState.Inactive);

        await Server.WaitAssertion(() =>
        {
            Assert.That(Modsuit.HasPower(suit), Is.False);
            Assert.That(Modsuit.GetParts(suit).Any(part => part.Comp.Sealed), Is.False);
            Assert.That(Modsuit.TryToggleActive(suit, SPlayer), Is.False, "A suit without power must not activate.");
        });
    }

    [Test]
    public async Task StrippedUnit_FoldsPartsAndReturnsItems()
    {
        var suit = await EquipSuit();
        var gloves = await EquipGloves();
        await Activate(suit);

        await Server.WaitAssertion(() =>
        {
            Assert.That(Inventory.CanUnequip(SPlayer, BackSlot, out _), Is.False, "The wearer must fold the suit first.");
            Assert.That(Inventory.TryUnequip(SPlayer, BackSlot, force: true));
        });
        await RunTicks(5);

        await Server.WaitAssertion(() =>
        {
            Assert.That(suit.Comp.State, Is.EqualTo(ModsuitState.Inactive));
            Assert.That(suit.Comp.Wearer, Is.Null);
            Assert.That(suit.Comp.PartContainer.ContainedEntities, Has.Count.EqualTo(suit.Comp.Parts.Count));
            Assert.That(GetWorn(GlovesSlot), Is.EqualTo(gloves));
        });
    }

    [Test]
    public async Task DeletedUnit_RemovesPartsAndReturnsItems()
    {
        var suit = await EquipSuit();
        var gloves = await EquipGloves();
        await Activate(suit);

        await Server.WaitPost(() => SEntMan.DeleteEntity(suit));
        await RunTicks(5);

        await Server.WaitAssertion(() =>
        {
            Assert.That(GetWorn(HeadSlot), Is.Null);
            Assert.That(GetWorn(GlovesSlot), Is.EqualTo(gloves));
        });
    }

    [Test]
    public async Task PartTakenByForce_FoldsAndFreesSlot()
    {
        var suit = await EquipSuit();
        var gloves = await EquipGloves();
        await Activate(suit);

        await Server.WaitAssertion(() => Assert.That(Inventory.TryUnequip(SPlayer, GlovesSlot, force: true)));
        await WaitForState(suit, ModsuitState.Inactive);

        await Server.WaitAssertion(() =>
        {
            Assert.That(Modsuit.TryGetPart(suit, GlovesSlot, out var part));
            Assert.That(suit.Comp.PartContainer.ContainedEntities, Does.Contain(part!.Value.Owner));
            Assert.That(GetWorn(GlovesSlot), Is.Null, "The slot must stay empty for whoever cleared it.");
            Assert.That(SEntMan.EntityExists(gloves));
        });
    }

    [Test]
    public async Task GibbedWearer_LeavesItemsFromUnderParts()
    {
        var suit = await EquipSuit();
        var gloves = await EquipGloves();
        await Activate(suit);

        await Server.WaitPost(() => _gibbing.Gib(SPlayer));
        await RunTicks(5);

        await Server.WaitAssertion(() =>
        {
            Assert.That(suit.Comp.PartContainer.ContainedEntities, Has.Count.EqualTo(suit.Comp.Parts.Count));
            Assert.That(SEntMan.EntityExists(gloves));
        });
    }

    [Test]
    public async Task Polymorph_MovesWholeSuitToNewBody()
    {
        var suit = await EquipSuit();
        var gloves = await EquipGloves();
        await Activate(suit);
        EntityUid? body = null;

        await Server.WaitPost(() => body = _polymorph.PolymorphEntity(SPlayer, new PolymorphConfiguration
        {
            Entity = PlayerPrototype,
            Inventory = PolymorphInventoryChange.Transfer,
        }));
        await RunTicks(5);

        await Server.WaitAssertion(() =>
        {
            Assert.That(suit.Comp.Wearer, Is.EqualTo(body));
            Assert.That(suit.Comp.PartContainer.ContainedEntities, Has.Count.EqualTo(suit.Comp.Parts.Count));
            Assert.That(Inventory.TryGetSlotEntity(body!.Value, GlovesSlot, out var worn));
            Assert.That(worn, Is.EqualTo(gloves));
        });
    }

    [Test]
    public async Task Install_RespectsComplexityAndConflicts()
    {
        var suit = await EquipSuit();

        Assert.That(await TryInstall(suit, ToggleModule));
        Assert.That(await TryInstall(suit, ToggleModule), Is.False, "The same module must not fit twice.");
        Assert.That(await TryInstall(suit, ConflictingModule), Is.False, "Modules with a common tag must conflict.");
        Assert.That(await TryInstall(suit, HeavyModule), Is.False, "Complexity must be limited.");

        Assert.That(Modsuit.GetUsedComplexity(suit), Is.EqualTo(4));
    }

    [Test]
    public async Task ToggleModule_WorksOnlyWhileSuitIsActive()
    {
        var suit = await EquipSuit();
        var module = await InsertModule(suit, ToggleModule);

        await Server.WaitAssertion(() =>
            Assert.That(Modsuit.TryUseModule(suit, module, SPlayer), Is.False, "The suit is still switched off."));

        await Activate(suit);
        await Server.WaitAssertion(() => Assert.That(Modsuit.TryUseModule(suit, module, SPlayer)));
        await RunTicks(5);

        await Server.WaitAssertion(() =>
        {
            Assert.That(module.Comp.Enabled);
            Assert.That(SEntMan.HasComponent<NoSlipComponent>(SPlayer));
            Assert.That(Modsuit.GetDraw(suit), Is.EqualTo(suit.Comp.BaseDraw + module.Comp.ActiveDraw).Within(0.001f));
        });
        await Client.WaitAssertion(() => Assert.That(CEntMan.HasComponent<NoSlipComponent>(CPlayer)));

        await Server.WaitAssertion(() => Assert.That(Modsuit.TryToggleActive(suit, SPlayer)));
        await RunTicks(5);

        await Server.WaitAssertion(() =>
        {
            Assert.That(module.Comp.Enabled, Is.False);
            Assert.That(SEntMan.HasComponent<NoSlipComponent>(SPlayer), Is.False);
        });
    }

    [Test]
    public async Task MagneticHarness_ReturnsGunDroppedByFall()
    {
        var suit = await EquipSuit();
        await InsertModule(suit, "SunriseModsuitModuleMagneticHarness");
        await Activate(suit);

        var gun = await PlaceInHands("WeaponPistolViper", 1, false);
        await Server.WaitAssertion(() =>
        {
            var ev = new DropHandItemsEvent();
            SEntMan.EventBus.RaiseLocalEvent(SPlayer, ref ev);
        });

        await RunSeconds(1);

        await Server.WaitAssertion(() =>
        {
            Assert.That(Inventory.TryGetSlotEntity(SPlayer, "suitstorage", out var returned));
            Assert.That(returned, Is.EqualTo(ToServer(gun)));
        });
    }

    [Test]
    public async Task EnergyShield_AbsorbsOneHitUntilRecharged()
    {
        var suit = await EquipSuit();
        await InsertModule(suit, ShieldModule);
        await Activate(suit);
        var attacker = ToServer(await SpawnTarget(PlayerPrototype));
        var chargedLayers = await CountHeadLayers();

        Assert.That(await HitPlayer(attacker), Is.EqualTo(FixedPoint2.Zero));
        Assert.That(await CountHeadLayers(), Is.EqualTo(chargedLayers - 1), "The spent shield is still drawn.");
        Assert.That(await HitPlayer(attacker), Is.GreaterThan(FixedPoint2.Zero));

        await RunSeconds(1.5f);

        Assert.That(await CountHeadLayers(), Is.EqualTo(chargedLayers), "The recharged shield is not drawn.");
        Assert.That(await HitPlayer(attacker), Is.EqualTo(FixedPoint2.Zero));
    }

    [Test]
    public async Task QuickMenu_OpensOnlyWithUsableModules()
    {
        var suit = await EquipSuit();
        await InsertModule(suit, HeavyModule);

        await Server.WaitAssertion(() => Assert.That(Modsuit.TryToggleQuickMenu(suit, SPlayer), Is.False));

        await InsertModule(suit, ToggleModule);
        await Server.WaitAssertion(() => Assert.That(Modsuit.TryToggleQuickMenu(suit, SPlayer)));
        await RunTicks(5);

        await Client.WaitAssertion(() =>
            Assert.That(CUiSys.IsUiOpen(ToClient(suit.Owner), ModsuitUiKey.QuickMenu, CPlayer)));
    }

    [Test]
    public async Task ModuleInterface_StaysOpenOnlyWhileSuitIsWorn()
    {
        var suit = await EquipSuit();
        var module = await InsertModule(suit, MapModule);

        await Server.WaitAssertion(() => Assert.That(Modsuit.TryUseModule(suit, module, SPlayer)));
        await RunTicks(10);

        await Server.WaitAssertion(() => Assert.That(SUiSys.IsUiOpen(module.Owner, StationMapUiKey.Key, SPlayer)));

        await Server.WaitAssertion(() => Assert.That(Inventory.TryUnequip(SPlayer, BackSlot, force: true)));
        await RunTicks(10);

        await Server.WaitAssertion(() => Assert.That(SUiSys.IsUiOpen(module.Owner, StationMapUiKey.Key, SPlayer), Is.False));
    }

    [Test]
    public async Task StatusReadout_ShowsWearerRightAfterOpening()
    {
        var suit = await EquipSuit();
        var module = await InsertModule(suit, StatusModule);
        await Activate(suit);

        await Server.WaitAssertion(() => Assert.That(Modsuit.TryUseModule(suit, module, SPlayer)));
        await RunTicks(10);

        var readout = GetControlFromField<HealthAnalyzerControl>("HealthAnalyzer", GetWindow<HealthAnalyzerWindow>());
        Assert.That(GetControlFromField<Label>("NoPatientDataText", readout).Visible, Is.False);
    }

    [Test]
    public async Task DnaLock_BindsToFirstWearer()
    {
        var suit = await EquipSuit(LockedSuit);
        var stranger = await SpawnTarget(PlayerPrototype);

        await Server.WaitAssertion(() =>
        {
            Assert.That(Inventory.TryUnequip(SPlayer, BackSlot, force: true));
            Assert.That(Modsuit.CanOperate(suit, SPlayer, quiet: true));
            Assert.That(Modsuit.CanOperate(suit, ToServer(stranger), quiet: true), Is.False);
        });
    }

    [Test]
    public async Task Panel_InstallsAndEjectsModuleFromHand()
    {
        var suit = await EquipSuit();

        await Server.WaitAssertion(() => Assert.That(SUiSys.TryOpenUi(suit.Owner, ModsuitUiKey.Panel, SPlayer)));
        await RunTicks(10);

        var window = GetWindow<ModsuitWindow>();
        var cells = GetControlFromField<GridContainer>("ModuleCells", window);
        var held = await PlaceInHands(ToggleModule);
        await RunTicks(5);

        await ClickControl(cells.GetChild(0));
        await RunTicks(10);

        var module = Modsuit.GetModules(suit).Single();
        Assert.That(FromServer(module.Owner), Is.EqualTo(held));
        Assert.That(((ModsuitCell) cells.GetChild(0)).Entity, Is.EqualTo(ToClient(held)));

        await ClickControl(cells.GetChild(0));
        await RunTicks(5);
        await ClickControl(GetControlFromField<Button>("EjectButton", window.ModuleInfo));
        await RunTicks(10);

        Assert.That(Modsuit.GetModules(suit), Is.Empty);
        Assert.That(HandSys.GetActiveItem((SPlayer, Hands)), Is.EqualTo(module.Owner));
        Assert.That(((ModsuitCell) cells.GetChild(0)).Entity, Is.Null);
    }

    private async Task<EntityUid> EquipGloves()
    {
        EntityUid gloves = default;

        await Server.WaitAssertion(() =>
        {
            gloves = SEntMan.SpawnEntity(Gloves, SEntMan.GetCoordinates(PlayerCoords));
            Assert.That(Inventory.TryEquip(SPlayer, gloves, GlovesSlot));
        });

        return gloves;
    }

    /// <summary>
    /// Бьёт игрока и возвращает урон, который до него дошёл.
    /// </summary>
    private async Task<FixedPoint2> HitPlayer(EntityUid attacker)
    {
        var dealt = FixedPoint2.Zero;
        var damage = new DamageSpecifier { DamageDict = { ["Blunt"] = 20 } };

        await Server.WaitPost(() => dealt = _damageable.ChangeDamage(SPlayer, damage, origin: attacker).GetTotal());
        await RunTicks(5);

        return dealt;
    }

    private async Task<int> CountHeadLayers()
    {
        var count = 0;

        await Client.WaitPost(() =>
            count = CEntMan.GetComponent<InventorySlotsComponent>(CPlayer).VisualLayerKeys[HeadSlot].Count);

        return count;
    }

    private async Task ToggleDeploy(Entity<ModsuitComponent> suit)
    {
        await Server.WaitAssertion(() => Assert.That(Modsuit.TryToggleDeploy(suit, SPlayer)));
        await RunTicks(5);
    }

    private EntityUid? GetWorn(string slot)
    {
        return Inventory.TryGetSlotEntity(SPlayer, slot, out var item) ? item : null;
    }

    private async Task<bool> TryInstall(Entity<ModsuitComponent> suit, string prototype)
    {
        var installed = false;
        var held = await PlaceInHands(prototype);

        await Server.WaitPost(() =>
            installed = Modsuit.TryInstallModule(suit, SEntity<ModsuitModuleComponent>(ToServer(held)), SPlayer));

        return installed;
    }
}
