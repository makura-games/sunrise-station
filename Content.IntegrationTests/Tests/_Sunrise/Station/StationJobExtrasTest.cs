#nullable enable
using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server._Sunrise.Station;
using Content.Server.GameTicking;
using Content.Server.GameTicking.Presets;
using Content.Server.Preferences.Managers;
using Content.Shared.Access;
using Content.Shared.Access.Systems;
using Content.Shared.CCVar;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Inventory;
using Content.Shared.Item;
using Content.Shared.Preferences;
using Content.Shared.Roles;
using Content.Shared.Storage;
using Robust.Shared.GameObjects;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._Sunrise.Station;

/// <summary>
/// Что роль получает на станции сверх обычного снаряжения и где оно оказывается.
/// </summary>
[TestOf(typeof(StationJobExtrasSystem))]
public sealed class StationJobExtrasTest : GameTest
{
    private const string Map = "SunriseJobExtrasTestMap";
    private const string Station = "SunriseJobExtrasTestStation";
    private const string SmallItem = "SunriseJobExtrasTestSmallItem";
    private const string HugeItem = "SunriseJobExtrasTestHugeItem";

    private static readonly ProtoId<JobPrototype> Janitor = "Janitor";
    private static readonly ProtoId<JobPrototype> Passenger = "Passenger";
    private static readonly ProtoId<AccessLevelPrototype> ExtraAccess = "External";

    [TestPrototypes]
    private static readonly string Prototypes = $@"
- type: entity
  id: {SmallItem}
  parent: BaseItem

- type: entity
  id: {HugeItem}
  parent: BaseItem
  components:
  - type: Item
    size: Ginormous

- type: entity
  id: {Station}
  parent: StandardNanotrasenStation
  components:
  - type: StationJobExtras
    jobs:
      {Janitor}:
        access: [ {ExtraAccess} ]
        items: [ {SmallItem}, {HugeItem} ]

- type: gameMap
  id: {Map}
  mapName: {Map}
  mapPath: /Maps/Test/empty.yml
  minPlayers: 0
  stations:
    Empty:
      stationProto: {Station}
      components:
        - type: StationNameSetup
          mapNameTemplate: ""Empty""
        - type: StationJobs
          availableJobs:
            {Janitor}: [ -1, -1 ]
            {Passenger}: [ -1, -1 ]
";

    [SidedDependency(Side.Server)] private readonly IServerPreferencesManager _preferences = default!;
    [SidedDependency(Side.Server)] private readonly AccessReaderSystem _access = default!;
    [SidedDependency(Side.Server)] private readonly GameTicker _ticker = default!;
    [SidedDependency(Side.Server)] private readonly InventorySystem _inventory = default!;
    [SidedDependency(Side.Server)] private readonly SharedHandsSystem _hands = default!;

    public override PoolSettings PoolSettings => new() { InLobby = true };

    [Test]
    [Description("A role gets its extras on top of its own gear and access, and the other roles get nothing.")]
    public async Task RoleGetsExtrasOnTopOfItsGear([Values] bool lateJoin)
    {
        var janitor = await AddPlayer(Janitor);
        var passenger = await AddPlayer(Passenger);

        await Server.WaitPost(() =>
        {
            Server.CfgMan.SetCVar(CCVars.GameMap, Map);
            _ticker.SetGamePreset((GamePresetPrototype?) null);
            _ticker.ToggleReady(janitor, !lateJoin);
            _ticker.ToggleReady(passenger, !lateJoin);
            _ticker.StartRound();
        });

        await Server.WaitAssertion(() =>
        {
            var station = SEntMan.AllEntities<StationJobExtrasComponent>().Single().Owner;
            if (lateJoin)
            {
                _ticker.MakeJoinGame(janitor, station, Janitor);
                _ticker.MakeJoinGame(passenger, station, Passenger);
            }

            var mob = janitor.AttachedEntity!.Value;
            var access = _access.FindAccessTags(mob);
            Assert.That(_inventory.TryGetSlotEntity(mob, "back", out var back), Is.True);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(access, Is.SupersetOf(SProtoMan.Index(Janitor).Access));
                Assert.That(access.Contains(ExtraAccess), Is.True);
                Assert.That(_access.FindAccessTags(passenger.AttachedEntity!.Value).Contains(ExtraAccess), Is.False);

                Assert.That(
                    SComp<StorageComponent>(back!.Value).Container.ContainedEntities,
                    Does.Contain(FindItem(SmallItem)));
                Assert.That(
                    _hands.IsHolding(mob, FindItem(HugeItem)),
                    Is.True,
                    "The item that does not fit is not in the hands");
            }
        });

        await Server.WaitPost(() => _ticker.RestartRound());
    }

    private async Task<ICommonSession> AddPlayer(ProtoId<JobPrototype> job)
    {
        var player = await Server.AddDummySession();
        await RunTicksSync(5);

        // Персонаж новичка случаен, а вместе с расой меняется и снаряжение.
        await Server.WaitPost(() => _preferences.SetProfile(player.UserId, 0, new HumanoidCharacterProfile()).Wait());
        await Pair.SetJobPriorities(player.UserId, (Passenger, JobPriority.Never), (job, JobPriority.High));
        return player;
    }

    /// <summary>
    /// Находит единственный предмет во всём мире: если его получил кто-то ещё, тест упадёт.
    /// </summary>
    private EntityUid FindItem(string prototype)
    {
        return SEntMan.AllEntities<ItemComponent>()
            .Single(item => SComp<MetaDataComponent>(item).EntityPrototype?.ID == prototype)
            .Owner;
    }
}
