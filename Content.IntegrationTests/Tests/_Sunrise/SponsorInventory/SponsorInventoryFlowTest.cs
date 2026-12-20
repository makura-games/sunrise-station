#nullable enable
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Threading;
using Content.Client._Sunrise.Lobby.UI;
using Content.Client._Sunrise.Sheetlets.SciFiStyle;
using Content.Client._Sunrise.Sponsor;
using Content.IntegrationTests.Fixtures;
using SponsorInventoryUiText = Content.Client._Sunrise.SponsorInventory.SponsorInventoryUiText;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server._Sunrise.SponsorInventory;
using Content.Server.Database;
using Content.Server.GameTicking;
using Content.Server.Preferences.Managers;
using Content.Shared._Sunrise.SponsorInventory;
using Content.Shared._Sunrise.SunriseCCVars;
using Content.Shared.CCVar;
using Content.Shared.Inventory;
using Content.Shared.Preferences;
using Content.Shared.Preferences.Loadouts;
using Content.Sunrise.Interfaces.Shared;
using NUnit.Framework.Interfaces;
using Robust.Client;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Log;
using Robust.Shared.Map;
using Robust.Shared.Network;
using ClientInventorySystem = Content.Client._Sunrise.SponsorInventory.SunriseInventorySystem;
using ServerInventorySystem = Content.Server._Sunrise.SponsorInventory.SunriseInventorySystem;

namespace Content.IntegrationTests.Tests._Sunrise.SponsorInventory;

/// <summary>
/// Проверяет серверную систему спонсорского инвентаря с подставным источником каталога и владения:
/// покупку, повторы с тем же ключом, доставку изменений клиенту и выдачу раскладки при спавне.
/// </summary>
[TestFixture]
[TestOf(typeof(ServerInventorySystem))]
public sealed class SponsorInventoryFlowTest : GameTest
{
    private const string Map = "SponsorInventoryTestMap";
    private const string PinItem = "test:pin";
    private const string HatItem = "test:hardhat";
    private const string PetItem = "test:pet";
    private const string Pack = "test:pack";
    private const string PinPrototype = "ClothingNeckLGBTPin";
    private const string HatPrototype = "ClothingHeadHatHardhatYellow";
    private const string PinLoadout = "ClothingNeckLGBTPin";
    private const string OtherLoadout = "ClothingNeckAllyPin";
    private const string NeckSlot = "neck";
    private const string HeadSlot = "head";
    private const string Passenger = "Passenger";
    private const string Engineer = "StationEngineer";
    private const string Assistant = "TechnicalAssistant";

    private static readonly DateTime TestNow = new(2026, 12, 8, 12, 0, 0, DateTimeKind.Utc);

    [TestPrototypes]
    private const string Prototypes = $@"
- type: gameMap
  id: {Map}
  mapName: {Map}
  mapPath: /Maps/Test/empty.yml
  minPlayers: 0
  stations:
    Empty:
      stationProto: StandardNanotrasenStation
      components:
        - type: StationNameSetup
          mapNameTemplate: ""Empty""
        - type: StationJobs
          availableJobs:
            {Passenger}: [ -1, -1 ]
";

    private readonly List<SponsorInventoryPurchaseResult> _clientResults = new();
    private ServerInventorySystem _serverInventory = default!;
    private ClientInventorySystem _clientInventory = default!;
    private bool _inventoryReady;

    public override PoolSettings PoolSettings => new()
    {
        DummyTicker = false,
        Connected = true,
        InLobby = true,
    };

    // Тест с переподключением оставляет пару в состоянии, которое проще не возвращать в пул.
    private static PoolSettings ReconnectSettings => new()
    {
        DummyTicker = false,
        Connected = true,
        InLobby = true,
        Dirty = true,
    };

    private NetUserId User => Client.User!.Value;

    [SetUp]
    public async Task SetUpInventory()
    {
        _serverInventory = Server.System<ServerInventorySystem>();
        _clientInventory = Client.System<ClientInventorySystem>();
        await Client.WaitPost(() => _clientInventory.InventoryPurchaseResultReceived += OnClientPurchaseResult);

        // Сервер и клиент в пуле общие для всех тестов, поэтому лимит покупок не должен зависеть от их порядка.
        await OverrideCVar(Side.Server, SunriseCCVars.SponsorInventoryPurchaseRateLimitCount, 1000);
        _inventoryReady = true;
    }

    [TearDown]
    public async Task TearDownInventory()
    {
        // После провала пара уничтожается целиком, возвращать её в исходное состояние незачем.
        if (!_inventoryReady || TestContext.CurrentContext.Result.Outcome.Status == TestStatus.Failed)
            return;

        await Client.WaitPost(() => _clientInventory.InventoryPurchaseResultReceived -= OnClientPurchaseResult);

        // На сервере пула с приватной частью зарегистрирован настоящий менеджер: его надо вернуть следующим тестам.
        Server.InstanceDependencyCollection.TryResolveType<IServerSponsorInventoryManager>(out var original);
        await Server.WaitPost(() => _serverInventory.SetInventoryManager(original));
    }

    [Test]
    public async Task LobbyPreparesStoreBeforeShopTabOpens()
    {
        var fake = await InstallManager();
        await RequestInventory(fake);
        var ui = Client.ResolveDependency<IUserInterfaceManager>();
        var controller = ui.GetUIController<SponsorWindowUIController>();

        // В тестовом клиенте кадры интерфейса продвигаем вручную. За кадр готовится хотя бы одна карточка.
        await Client.WaitPost(() =>
        {
            foreach (var _ in fake.Catalog.Items)
                controller.FrameUpdate(default);
        });
        await Client.WaitAssertion(() => Assert.That(ui.WindowRoot.Children.OfType<SponsorWindow>(), Is.Empty));

        await Client.WaitPost(controller.OpenWindow);
        await Client.WaitPost(() =>
        {
            foreach (var _ in fake.Catalog.Items)
                controller.FrameUpdate(default);

            ui.WindowRoot.Children.OfType<SponsorWindow>().Single().StoreCatalogScroll.ForceRunStyleUpdate();
        });
        await Client.WaitAssertion(() =>
        {
            var window = ui.WindowRoot.Children.OfType<SponsorWindow>().Single();
            Assert.That(window.MainContent.Visible, Is.True);
            Assert.That(window.StoreCatalogGrid.ChildCount, Is.EqualTo(fake.Catalog.Items.Count));
            var scrollbar = window.StoreCatalogScroll.Children.OfType<VScrollBar>().Single();
            Assert.That(scrollbar.TryGetStyleProperty<StyleBoxFlat>(ScrollBar.StylePropertyGrabber, out var grabber), Is.True);
            Assert.That(grabber!.BackgroundColor, Is.EqualTo(SciFiPalette.AccentDim));

            var loc = Client.ResolveDependency<ILocalizationManager>();
            Assert.That(window.StoreFilterList.Children.OfType<Button>().Select(button => button.Text),
                Is.EqualTo(new[]
                {
                    loc.GetString("donation-terminal-shop-filter-any"),
                    loc.GetString("donation-terminal-shop-filter-not-owned"),
                    loc.GetString("donation-terminal-shop-filter-owned"),
                }));
        });
        await Client.WaitPost(controller.ToggleWindow);
    }

    [Test]
    public async Task DisabledSponsorWindowBlocksPurchasesButKeepsOwnedItems()
    {
        var fake = await InstallManager(Entry("entry-1", PinItem));
        await OverrideCVar(Side.Server, SunriseCCVars.SponsorWindowEnabled, false);
        await RequestInventory(fake);
        await SendPurchase(HatItem, ClientInventorySystem.CreatePurchaseKey());
        await Client.WaitAssertion(() =>
        {
            Assert.That(_clientInventory.PurchaseInFlight, Is.False);
            Assert.That(_clientInventory.Ownership.IsItemAvailable(PinItem), Is.True);
        });

        // Даже если клиент отправит запрос напрямую, сервер не должен передавать покупку сайту.
        await Client.WaitPost(() => Client.ResolveDependency<IEntityManager>().EntityNetManager.SendSystemNetworkMessage(
            new SunriseInventoryPurchaseRequestEvent(null, Pack, ClientInventorySystem.CreatePurchaseKey())));
        await WaitFor(() => _clientResults.Count == 1);
        Assert.That(_clientResults.Single().Error, Is.EqualTo(SponsorInventoryPurchaseError.Unavailable));
        Assert.That(fake.PurchaseRequests, Is.Empty);
    }

    [Test]
    public async Task DisablingSponsorWindowStopsPurchaseRetries()
    {
        var fake = await InstallManager();
        await RequestInventory(fake);
        var pending = new TaskCompletionSource<SponsorInventoryPurchaseResult>();
        await Server.WaitPost(() => fake.PendingPurchase = pending);
        await SendPurchase(HatItem, ClientInventorySystem.CreatePurchaseKey());
        await WaitFor(() => fake.PurchaseRequests.Count == 1);

        await OverrideCVar(Side.Server, SunriseCCVars.SponsorWindowEnabled, false);
        await Server.WaitPost(() => pending.SetResult(SponsorInventoryPurchaseResult.Failed(SponsorInventoryPurchaseError.Timeout)));
        await WaitFor(() => _clientResults.Count == 1);
        Assert.That(_clientResults.Single().Error, Is.EqualTo(SponsorInventoryPurchaseError.OutcomeUnknown));
        Assert.That(fake.PurchaseRequests, Has.Count.EqualTo(1));
    }

    [Test]
    public async Task PurchaseDeliversOnlyNewEntries()
    {
        var fake = await InstallManager(Entry("entry-1", PinItem));
        await RequestInventory(fake);

        Assert.Multiple(() =>
        {
            Assert.That(_clientInventory.Ownership.IsItemAvailable(PinItem), Is.True);
            Assert.That(_clientInventory.Ownership.IsItemAvailable(HatItem), Is.False);
            Assert.That(_clientInventory.GetBalance(), Is.EqualTo(fake.Balance));
        });

        await Server.WaitPost(() => fake.PurchaseResults.Enqueue(Success("entry-2", HatItem, balance: 60)));
        var key = ClientInventorySystem.CreatePurchaseKey();
        await SendPurchase(HatItem, key);
        await WaitFor(() => _clientResults.Count == 1);

        Assert.Multiple(() =>
        {
            Assert.That(_clientResults[0].Success, Is.True);
            Assert.That(_clientResults[0].Entries.Select(entry => entry.Id), Is.EqualTo(new[] { "entry-2" }));
            Assert.That(_clientInventory.Ownership.IsItemAvailable(HatItem), Is.True);
            Assert.That(_clientInventory.Ownership.IsItemAvailable(PinItem), Is.True);
            Assert.That(_clientInventory.Ownership.Entries.Count, Is.EqualTo(2));
            Assert.That(_clientInventory.GetBalance(), Is.EqualTo(60));

            Assert.That(fake.PurchaseRequests.Count, Is.EqualTo(1));
            Assert.That(fake.PurchaseRequests[0].ItemId, Is.EqualTo(HatItem));
            Assert.That(fake.PurchaseRequests[0].PackId, Is.Null);
            Assert.That(fake.PurchaseRequests[0].IdempotencyKey, Is.EqualTo(key));
        });
    }

    [Test]
    public async Task TimedOutPurchaseIsRetriedWithSameKey()
    {
        var fake = await InstallManager();
        await RequestInventory(fake);

        await Server.WaitPost(() =>
        {
            fake.PurchaseResults.Enqueue(SponsorInventoryPurchaseResult.Failed(SponsorInventoryPurchaseError.Timeout));
            fake.PurchaseResults.Enqueue(Success("entry-1", HatItem, balance: 60));
        });
        var key = ClientInventorySystem.CreatePurchaseKey();
        await SendPurchase(HatItem, key);
        await WaitFor(() => _clientResults.Count == 1);

        Assert.Multiple(() =>
        {
            Assert.That(_clientResults[0].Success, Is.True);
            Assert.That(_clientInventory.Ownership.IsItemAvailable(HatItem), Is.True);
            Assert.That(fake.PurchaseRequests.Count, Is.EqualTo(2));
            Assert.That(fake.PurchaseRequests.Select(request => request.IdempotencyKey), Is.All.EqualTo(key));
        });
    }

    [Test]
    public async Task ExhaustedRetriesReportUnknownOutcome()
    {
        await OverrideCVar(Side.Server, SunriseCCVars.SponsorInventoryPurchaseRetries, 1);

        var fake = await InstallManager();
        await RequestInventory(fake);
        var refreshes = fake.RefreshCount;

        // Очередь ответов пуста: подставной менеджер на каждую попытку отвечает отсутствием ответа.
        var key = ClientInventorySystem.CreatePurchaseKey();
        await SendPurchase(HatItem, key);
        await WaitFor(() => _clientResults.Count == 1);

        Assert.Multiple(() =>
        {
            Assert.That(_clientResults[0].Success, Is.False);
            Assert.That(_clientResults[0].Error, Is.EqualTo(SponsorInventoryPurchaseError.OutcomeUnknown));
            Assert.That(_clientInventory.Ownership.IsItemAvailable(HatItem), Is.False);
            Assert.That(fake.PurchaseRequests.Count, Is.EqualTo(2));
            Assert.That(fake.PurchaseRequests.Select(request => request.IdempotencyKey), Is.All.EqualTo(key));

            // Исход неизвестен, поэтому инвентарь перечитывается.
            Assert.That(fake.RefreshCount, Is.EqualTo(refreshes + 1));
        });
    }

    [Test]
    public async Task SecondPurchaseWaitsForTheFirst()
    {
        var fake = await InstallManager();
        await RequestInventory(fake);

        var pending = new TaskCompletionSource<SponsorInventoryPurchaseResult>();
        await Server.WaitPost(() => fake.PendingPurchase = pending);
        await SendPurchase(HatItem, ClientInventorySystem.CreatePurchaseKey());
        await WaitFor(() => fake.PurchaseRequests.Count == 1);

        await SendPurchase(PinItem, ClientInventorySystem.CreatePurchaseKey());
        await WaitFor(() => _clientResults.Count == 1);

        Assert.Multiple(() =>
        {
            Assert.That(_clientResults[0].Error, Is.EqualTo(SponsorInventoryPurchaseError.Busy));
            Assert.That(fake.PurchaseRequests.Count, Is.EqualTo(1));
        });

        await Server.WaitPost(() => pending.SetResult(Success("entry-1", HatItem, balance: 60)));
        await WaitFor(() => _clientResults.Count == 2);

        Assert.Multiple(() =>
        {
            Assert.That(_clientResults[1].Success, Is.True);
            Assert.That(_clientInventory.Ownership.IsItemAvailable(HatItem), Is.True);
            Assert.That(_clientInventory.Ownership.IsItemAvailable(PinItem), Is.False);
        });
    }

    [Test]
    public async Task InvalidPurchaseRequestsDoNotReachTheManager()
    {
        var fake = await InstallManager();
        await RequestInventory(fake);

        await SendPurchase("test:missing", ClientInventorySystem.CreatePurchaseKey());
        await WaitFor(() => _clientResults.Count == 1);
        await SendPurchase(HatItem, "not-a-key");
        await WaitFor(() => _clientResults.Count == 2);

        Assert.Multiple(() =>
        {
            Assert.That(_clientResults[0].Error, Is.EqualTo(SponsorInventoryPurchaseError.UnknownItem));
            Assert.That(_clientResults[1].Error, Is.EqualTo(SponsorInventoryPurchaseError.InvalidRequest));
            Assert.That(fake.PurchaseRequests, Is.Empty);
        });
    }

    [Test]
    public async Task PackPurchaseDeliversEveryItem()
    {
        var fake = await InstallManager(
            [new SponsorInventoryPackInfo { Id = Pack, PreviewItemId = PinItem, ItemIds = [PinItem, HatItem], Price = 2 }]);
        await RequestInventory(fake);
        Assert.That(_clientInventory.Catalog.TryGetPack(Pack, out _), Is.True);

        await Server.WaitPost(() => fake.PurchaseResults.Enqueue(new SponsorInventoryPurchaseResult
        {
            Success = true,
            Entries = [Entry("entry-1", PinItem), Entry("entry-2", HatItem)],
            OperationId = Guid.NewGuid().ToString(),
            Balance = 40,
            Revision = "rev-2",
        }));
        var key = ClientInventorySystem.CreatePurchaseKey();
        await SendPurchase(null, key, Pack);
        await WaitFor(() => _clientResults.Count == 1);

        Assert.Multiple(() =>
        {
            Assert.That(_clientResults[0].Success, Is.True);
            Assert.That(_clientInventory.Ownership.IsItemAvailable(PinItem), Is.True);
            Assert.That(_clientInventory.Ownership.IsItemAvailable(HatItem), Is.True);
            Assert.That(_clientInventory.GetBalance(), Is.EqualTo(40));

            Assert.That(fake.PurchaseRequests.Count, Is.EqualTo(1));
            Assert.That(fake.PurchaseRequests[0].PackId, Is.EqualTo(Pack));
            Assert.That(fake.PurchaseRequests[0].ItemId, Is.Null);
            Assert.That(fake.PurchaseRequests[0].IdempotencyKey, Is.EqualTo(key));
        });

        await SendPurchase(null, ClientInventorySystem.CreatePurchaseKey(), "test:missing-pack");
        await WaitFor(() => _clientResults.Count == 2);
        await SendPurchase(PinItem, ClientInventorySystem.CreatePurchaseKey(), Pack);
        await WaitFor(() => _clientResults.Count == 3);

        Assert.Multiple(() =>
        {
            Assert.That(_clientResults[1].Error, Is.EqualTo(SponsorInventoryPurchaseError.UnknownPack));
            Assert.That(_clientResults[2].Error, Is.EqualTo(SponsorInventoryPurchaseError.InvalidRequest));
            Assert.That(fake.PurchaseRequests.Count, Is.EqualTo(1));
        });
    }

    [Test]
    public async Task PurchasesOverTheRateLimitDoNotReachTheManager()
    {
        const int limit = 2;
        const int sent = 6;

        var fake = await InstallManager();
        await RequestInventory(fake);
        await OverrideCVar(Side.Server, SunriseCCVars.SponsorInventoryPurchaseRateLimitCount, limit);

        await Server.WaitPost(() =>
        {
            for (var i = 0; i < sent; i++)
            {
                fake.PurchaseResults.Enqueue(
                    SponsorInventoryPurchaseResult.Failed(SponsorInventoryPurchaseError.InsufficientBalance));
            }
        });

        var unresolvedAfterLimit = new List<bool>();
        for (var i = 0; i < sent; i++)
        {
            await SendPurchase(HatItem, ClientInventorySystem.CreatePurchaseKey());
            await WaitFor(() => _clientResults.Count == i + 1);

            if (_clientResults[i].Error == SponsorInventoryPurchaseError.RateLimited)
                unresolvedAfterLimit.Add(_clientInventory.HasUnresolvedPurchase(HatItem, null));
        }

        var limited = _clientResults.Count(result => result.Error == SponsorInventoryPurchaseError.RateLimited);
        Assert.Multiple(() =>
        {
            // Окно лимита на сервере из пула могло начаться в прошлом тесте и смениться посреди этого,
            // поэтому пропущенных запросов не больше двух лимитов, а точное их число не проверяется.
            Assert.That(limited, Is.GreaterThanOrEqualTo(sent - 2 * limit));
            Assert.That(
                _clientResults.Where(result => result.Error != SponsorInventoryPurchaseError.RateLimited)
                    .Select(result => result.Error),
                Is.All.EqualTo(SponsorInventoryPurchaseError.InsufficientBalance));
            Assert.That(fake.PurchaseRequests.Count, Is.EqualTo(sent - limited));

            // Отказ по лимиту не завершает попытку: повтор пойдёт с тем же ключом.
            Assert.That(unresolvedAfterLimit, Is.All.True);
        });
    }

    [Test]
    public async Task PurchaseResultWithoutListenerWaitsToBeTaken()
    {
        var fake = await InstallManager();
        await RequestInventory(fake);

        // Слушателя нет, как при закрытом окне спонсора.
        await Client.WaitPost(() => _clientInventory.InventoryPurchaseResultReceived -= OnClientPurchaseResult);
        await Server.WaitPost(() => fake.PurchaseResults.Enqueue(Success("entry-1", HatItem, balance: 60)));

        var key = string.Empty;
        var unresolvedAfterSend = false;
        await Client.WaitPost(() =>
        {
            key = _clientInventory.GetPurchaseKey(HatItem, null);
            _clientInventory.PurchaseInventoryItem(HatItem, null, key);
            unresolvedAfterSend = _clientInventory.HasUnresolvedPurchase(HatItem, null);
        });
        await WaitFor(() => !_clientInventory.PurchaseInFlight);

        SponsorInventoryPurchaseResult? taken = null;
        var takenAgain = true;
        var nextKey = string.Empty;
        await Client.WaitPost(() =>
        {
            _clientInventory.TryTakeUnseenPurchaseResult(out taken);
            takenAgain = _clientInventory.TryTakeUnseenPurchaseResult(out _);
            nextKey = _clientInventory.GetPurchaseKey(HatItem, null);
            _clientInventory.CancelPurchaseAttempt();
        });

        Assert.Multiple(() =>
        {
            Assert.That(unresolvedAfterSend, Is.True);
            Assert.That(_clientResults, Is.Empty);

            // Состояние клиента обновилось без окна.
            Assert.That(_clientInventory.Ownership.IsItemAvailable(HatItem), Is.True);
            Assert.That(_clientInventory.GetBalance(), Is.EqualTo(60));
            Assert.That(_clientInventory.HasUnresolvedPurchase(HatItem, null), Is.False);

            Assert.That(taken?.Success, Is.True);
            Assert.That(takenAgain, Is.False);
            Assert.That(fake.PurchaseRequests.Single().IdempotencyKey, Is.EqualTo(key));

            // Определённый ответ завершил попытку: следующая покупка получает новый ключ.
            Assert.That(nextKey, Is.Not.EqualTo(key));
        });
    }

    [Test]
    public async Task UnansweredPurchaseKeepsItsKey()
    {
        await OverrideCVar(Side.Server, SunriseCCVars.SponsorInventoryPurchaseRetries, 0);

        var fake = await InstallManager();
        await RequestInventory(fake);

        var key = string.Empty;
        await Client.WaitPost(() =>
        {
            key = _clientInventory.GetPurchaseKey(HatItem, null);
            _clientInventory.PurchaseInventoryItem(HatItem, null, key);
        });
        await WaitFor(() => _clientResults.Count == 1);

        var sameItemKey = string.Empty;
        var unresolved = false;
        var otherItemKey = string.Empty;
        await Client.WaitPost(() =>
        {
            // Отмена подтверждения не сбрасывает уже отправленную попытку.
            _clientInventory.CancelPurchaseAttempt();
            unresolved = _clientInventory.HasUnresolvedPurchase(HatItem, null);
            sameItemKey = _clientInventory.GetPurchaseKey(HatItem, null);
            otherItemKey = _clientInventory.GetPurchaseKey(PinItem, null);
            _clientInventory.CancelPurchaseAttempt();
        });

        Assert.Multiple(() =>
        {
            Assert.That(_clientResults[0].Error, Is.EqualTo(SponsorInventoryPurchaseError.OutcomeUnknown));
            Assert.That(unresolved, Is.True);
            Assert.That(sameItemKey, Is.EqualTo(key));
            Assert.That(otherItemKey, Is.Not.EqualTo(key));
        });
    }

    [Test]
    public async Task ClientLayoutIsSavedByTheServer()
    {
        await UseDefaultCharacter();
        var fake = await InstallManager(Entry("entry-1", PinItem));
        await RequestInventory(fake);

        var layout = new SunriseInventoryProfile();
        layout.Global.SlotItems[NeckSlot] = PinItem;
        layout.Global.SlotItems[HeadSlot] = HatItem;
        await Client.WaitPost(() => _clientInventory.SetInventoryProfile(0, layout));

        var db = Server.ResolveDependency<IServerDbManager>();
        var user = User;
        DatabaseSponsorInventoryProfile? stored = null;
        for (var attempt = 0; attempt < 60 && stored == null; attempt++)
        {
            await RunTicksSync(5);
            stored = await db.GetSponsorInventoryProfileAsync(user, 0);
        }

        Assert.That(stored, Is.Not.Null, "Layout did not reach the database.");
        Assert.That(SunriseInventoryProfileJson.TryDeserialize(stored!.ProfileJson, out var saved), Is.True);
        Assert.Multiple(() =>
        {
            // Шляпой игрок не владеет, поэтому в сохранённой раскладке её нет.
            Assert.That(saved!.Global.SlotItems, Is.EquivalentTo(new Dictionary<string, string> { [NeckSlot] = PinItem }));
            Assert.That(
                _clientInventory.GetInventoryProfile(0).Global.SlotItems,
                Is.EquivalentTo(new Dictionary<string, string> { [NeckSlot] = PinItem }));
        });

        await Client.WaitPost(() => _clientInventory.SetInventoryProfile(0, new SunriseInventoryProfile()));
        for (var attempt = 0; attempt < 60 && stored != null; attempt++)
        {
            await RunTicksSync(5);
            stored = await db.GetSponsorInventoryProfileAsync(user, 0);
        }

        Assert.That(stored, Is.Null, "Empty layout did not remove the stored one.");
    }

    [Test]
    [PairConfig(nameof(ReconnectSettings))]
    public async Task DisconnectDropsInventoryOfThePreviousServer()
    {
        var fake = await InstallManager(Entry("entry-1", PinItem));
        await RequestInventory(fake);

        // Клиентский менеджер есть только в сборке с приватной частью.
        Client.InstanceDependencyCollection.TryResolveType<IClientSponsorInventoryManager>(out var clientManager);
        var previous = _clientInventory;
        var userName = ServerSession!.Name;
        Assert.Multiple(() =>
        {
            Assert.That(previous.Ownership.IsItemAvailable(PinItem), Is.True);
            if (clientManager != null)
                Assert.That(clientManager.Catalog.Items, Is.Not.Empty);
        });

        await Client.WaitPost(() => Client.ResolveDependency<IClientNetManager>().ClientDisconnect("For testing"));
        await RunTicksSync(20);

        Assert.Multiple(() =>
        {
            Assert.That(previous.HasInventoryData, Is.False);
            Assert.That(previous.Ownership.IsItemAvailable(PinItem), Is.False);
            Assert.That(previous.Catalog.Items, Is.Empty);
            if (clientManager != null)
                Assert.That(clientManager.Catalog.Items, Is.Empty);
        });

        Client.SetConnectTarget(Server);
        var baseClient = Client.ResolveDependency<IBaseClient>();
        await Client.WaitPost(() =>
        {
            baseClient.PlayerNameOverride = userName;
            baseClient.ConnectToServer(new System.Net.DnsEndPoint("localhost", 1212));
        });
        await RunTicksSync(20);

        // После подключения у клиента новый экземпляр системы, и данные он получает заново.
        _clientInventory = Client.System<ClientInventorySystem>();
        Assert.That(_clientInventory, Is.Not.SameAs(previous));
        await RequestInventory(fake);

        Assert.Multiple(() =>
        {
            Assert.That(_clientInventory.Ownership.IsItemAvailable(PinItem), Is.True);
            if (clientManager != null)
                Assert.That(clientManager.Catalog.Items, Is.Not.Empty);
        });
    }

    [Test]
    public async Task ClientDollTriesItemsOn()
    {
        EntityUid pin = default;
        await Client.WaitAssertion(() =>
        {
            var inventory = Client.System<InventorySystem>();
            var species = CProtoMan.Index(HumanoidCharacterProfile.DefaultSpecies);

            // Кукла лобби и примеряемые предметы живут вне карты.
            var doll = CEntMan.SpawnEntity(species.DollPrototype, MapCoordinates.Nullspace);
            pin = CEntMan.SpawnEntity(PinPrototype, MapCoordinates.Nullspace);
            var otherPin = CEntMan.SpawnEntity(OtherLoadout, MapCoordinates.Nullspace);
            var hat = CEntMan.SpawnEntity(HatPrototype, MapCoordinates.Nullspace);

            Assert.That(_clientInventory.TryReplaceSlotItem(doll, NeckSlot, pin, force: true), Is.True);
            Assert.That(inventory.TryGetSlotEntity(doll, NeckSlot, out var worn) && worn == pin, Is.True);

            // Слот меняется сразу, а вытесненный предмет удаляется в конце тика через QueueDel.
            Assert.That(_clientInventory.TryReplaceSlotItem(doll, NeckSlot, otherPin, force: true), Is.True);
            Assert.Multiple(() =>
            {
                Assert.That(inventory.TryGetSlotEntity(doll, NeckSlot, out worn) && worn == otherPin, Is.True);
                Assert.That(CEntMan.IsQueuedForDeletion(pin), Is.True);
            });

            // Проверка возможности экипировки тоже проходит для сущности вне карты.
            Assert.That(_clientInventory.TryReplaceSlotItem(doll, HeadSlot, hat, force: false), Is.True);
            Assert.That(inventory.TryGetSlotEntity(doll, HeadSlot, out worn) && worn == hat, Is.True);

            CEntMan.DeleteEntity(doll);
        });

        await RunTicksSync(1);
        await Client.WaitAssertion(() => Assert.That(CEntMan.EntityExists(pin), Is.False));
    }

    [Test]
    public async Task InventoryChangeReachesConnectedClient()
    {
        var fake = await InstallManager(Entry("entry-1", PinItem));
        await RequestInventory(fake);
        Assert.That(_clientInventory.Ownership.IsItemAvailable(PinItem), Is.True);

        var user = User;
        await Server.WaitPost(() =>
        {
            fake.Balance = 5;
            fake.SetEntries(user, Entry("entry-1", PinItem, SponsorInventoryEntryStatus.Suspended));
            fake.RaiseInventoryChanged(user);
        });
        await WaitFor(() => !_clientInventory.Ownership.IsItemAvailable(PinItem));

        Assert.Multiple(() =>
        {
            // Приостановленная запись остаётся у клиента для отображения, но доступа не даёт.
            Assert.That(_clientInventory.Ownership.GetEntries(PinItem).Count, Is.EqualTo(1));
            Assert.That(_clientInventory.GetBalance(), Is.EqualTo(5));
            Assert.That(_clientInventory.Ownership.GetEntries(PinItem)[0].PlaytimeLocked, Is.False);
        });
    }

    [Test]
    public async Task PlaytimeLockedEntryReachesClientWithItsText()
    {
        var locked = Entry("entry-1", PinItem, SponsorInventoryEntryStatus.Suspended);
        locked.Source = SponsorInventoryEntrySource.Subscription;
        locked.OwnershipType = SponsorInventoryOwnershipType.Subscription;
        locked.PlaytimeLocked = true;

        var fake = await InstallManager(locked);
        await RequestInventory(fake);

        var entry = _clientInventory.Ownership.GetEntries(PinItem).Single();
        Assert.Multiple(() =>
        {
            Assert.That(entry.PlaytimeLocked, Is.True);
            Assert.That(_clientInventory.Ownership.IsItemAvailable(PinItem), Is.False);
        });

        await Client.WaitAssertion(() =>
        {
            var loc = Client.ResolveDependency<ILocalizationManager>();
            Assert.Multiple(() =>
            {
                Assert.That(loc.HasString(SponsorInventoryUiText.SuspendedKey), Is.True);
                Assert.That(loc.HasString(SponsorInventoryUiText.SuspendedPlaytimeKey), Is.True);
                Assert.That(loc.HasString(SponsorInventoryUiText.SuspendedPlaytimeHoursKey), Is.True);
            });

            var renewal = loc.GetString(SponsorInventoryUiText.SuspendedKey);
            var withHours = SponsorInventoryUiText.GetSuspendedText(entry.PlaytimeLocked, new SponsorPlaytimeProgress(2, 5));
            var withoutHours = SponsorInventoryUiText.GetSuspendedText(entry.PlaytimeLocked, null);
            Assert.Multiple(() =>
            {
                Assert.That(withHours, Does.Contain("2").And.Contain("5"));
                Assert.That(withHours, Is.Not.EqualTo(renewal));
                Assert.That(withoutHours, Is.Not.EqualTo(renewal).And.Not.EqualTo(withHours));
            });
        });
    }

    [Test]
    public async Task LayoutIsAppliedOnSpawn()
    {
        var mob = await SpawnWithPinLayout(expireBeforeSpawn: false);

        await Server.WaitAssertion(() => Assert.That(GetSlotPrototype(mob, NeckSlot), Is.EqualTo(PinPrototype)));

        await FinishRound();
    }

    [Test]
    public async Task ExpiredEntryIsNotAppliedOnSpawn()
    {
        var mob = await SpawnWithPinLayout(expireBeforeSpawn: true);

        await Server.WaitAssertion(() => Assert.That(GetSlotPrototype(mob, NeckSlot), Is.Not.EqualTo(PinPrototype)));

        await FinishRound();
    }

    [Test]
    public async Task LayoutValidationFollowsOwnership()
    {
        await Server.WaitAssertion(() =>
        {
            var catalog = new SponsorInventoryCatalog(
                "validation",
                CreateItems().Append(new SponsorInventoryItemInfo
                {
                    Id = PetItem,
                    Kind = SponsorInventoryItemKind.Pet,
                    Prototype = PinPrototype,
                }),
                []);
            var now = TestNow;
            var owned = new SponsorInventoryOwnership(
                catalog,
                [
                    Entry("entry-1", PinItem),
                    Entry("entry-2", HatItem, expiresAt: TestNow.AddHours(1)),
                    Entry("entry-3", PetItem),
                ],
                () => now);

            Assert.Multiple(() =>
            {
                Assert.That(SunriseInventoryValidation.CanUseItem(PinItem, null, SProtoMan, owned), Is.True);
                Assert.That(SunriseInventoryValidation.CanUseItem(PinItem, Passenger, SProtoMan, owned), Is.True);
                Assert.That(SunriseInventoryValidation.CanUseItem("test:missing", null, SProtoMan, owned), Is.False);

                // Предмет отдела доступен его профессиям, кроме исключённой, и недоступен без выбранной профессии.
                Assert.That(SunriseInventoryValidation.CanUseItem(HatItem, Engineer, SProtoMan, owned), Is.True);
                Assert.That(SunriseInventoryValidation.CanUseItem(HatItem, Assistant, SProtoMan, owned), Is.False);
                Assert.That(SunriseInventoryValidation.CanUseItem(HatItem, Passenger, SProtoMan, owned), Is.False);
                Assert.That(SunriseInventoryValidation.CanUseItem(HatItem, null, SProtoMan, owned), Is.False);

                // В раскладку попадает только экипировка.
                Assert.That(SunriseInventoryValidation.CanUseItem(PetItem, null, SProtoMan, owned), Is.False);
            });

            var layout = new SunriseInventoryProfile();
            layout.Global.SlotItems[NeckSlot] = PinItem;
            layout.Global.SlotItems[HeadSlot] = HatItem;
            layout.Global.SlotItems["ears"] = PetItem;
            layout.Global.BagItems.Add(PinItem);
            layout.Global.BagItems.Add("test:missing");
            layout.Jobs[Engineer] = new SunriseInventorySelection { SlotItems = { [HeadSlot] = HatItem } };
            layout.Jobs[Assistant] = new SunriseInventorySelection { SlotItems = { [HeadSlot] = HatItem } };
            layout.Jobs[Passenger] = new SunriseInventorySelection { SlotItems = { [HeadSlot] = HatItem } };
            layout.Jobs["SponsorInventoryTestMissingJob"] = new SunriseInventorySelection { SlotItems = { [NeckSlot] = PinItem } };

            var valid = SunriseInventoryValidation.EnsureValid(layout, SProtoMan, owned);
            Assert.Multiple(() =>
            {
                Assert.That(valid.Global.SlotItems, Is.EquivalentTo(new Dictionary<string, string> { [NeckSlot] = PinItem }));
                Assert.That(valid.Global.BagItems, Is.Empty);
                Assert.That(valid.Jobs.Keys, Is.EquivalentTo(new[] { Engineer }));
                Assert.That(valid.Jobs[Engineer].SlotItems[HeadSlot], Is.EqualTo(HatItem));

                // Исходная раскладка не меняется: предмет вернётся, когда запись снова начнёт действовать.
                Assert.That(layout.Global.SlotItems.Count, Is.EqualTo(3));
            });

            // Тот же снимок после истечения срока записи.
            now = TestNow.AddHours(2);
            var expired = SunriseInventoryValidation.EnsureValid(layout, SProtoMan, owned);
            Assert.Multiple(() =>
            {
                Assert.That(expired.Global.SlotItems.Keys, Is.EquivalentTo(new[] { NeckSlot }));
                Assert.That(expired.Jobs, Is.Empty);
                Assert.That(SunriseInventoryValidation.CanUseItem(HatItem, Engineer, SProtoMan, owned), Is.False);
            });

            var nothing = new SponsorInventoryOwnership(catalog, [], () => now);
            Assert.That(SunriseInventoryValidation.EnsureValid(layout, SProtoMan, nothing).IsEmpty(), Is.True);

            var pinLoadout = SProtoMan.Index<LoadoutPrototype>(PinLoadout);
            var otherLoadout = SProtoMan.Index<LoadoutPrototype>(OtherLoadout);
            var manager = new FakeInventoryManager(catalog);
            var owner = new NetUserId(Guid.NewGuid());
            var stranger = new NetUserId(Guid.NewGuid());
            manager.SetEntries(owner, Entry("entry-1", PinItem));

            Assert.Multiple(() =>
            {
                Assert.That(SunriseInventoryValidation.CanUseLoadout(pinLoadout, SProtoMan, owned), Is.True);
                Assert.That(SunriseInventoryValidation.CanUseLoadout(pinLoadout, SProtoMan, nothing), Is.False);
                Assert.That(SunriseInventoryValidation.CanUseLoadout(otherLoadout, SProtoMan, nothing), Is.True);

                // Пока владение игрока неизвестно, предмет каталога в обычном loadout недоступен.
                Assert.That(SunriseInventoryValidation.CanUseLoadout(pinLoadout, SProtoMan, manager, owner), Is.True);
                Assert.That(SunriseInventoryValidation.CanUseLoadout(pinLoadout, SProtoMan, manager, stranger), Is.False);
                Assert.That(SunriseInventoryValidation.CanUseLoadout(otherLoadout, SProtoMan, manager, stranger), Is.True);
            });
        });
    }

    [Test]
    public async Task CatalogSkipsItemsWithoutGamePrototypes()
    {
        await Server.WaitAssertion(() =>
        {
            var sawmill = Server.ResolveDependency<ILogManager>().GetSawmill("test.sponsor_inventory");
            var items = CreateItems().Append(new SponsorInventoryItemInfo
            {
                Id = "test:missing",
                Kind = SponsorInventoryItemKind.Equipment,
                Prototype = "SponsorInventoryTestMissingPrototype",
            });
            SponsorInventoryPackInfo[] packs =
            [
                new() { Id = "test:pack", PreviewItemId = PinItem, ItemIds = [PinItem, HatItem] },
                new() { Id = "test:broken-pack", ItemIds = [PinItem, "test:missing"] },
            ];

            var catalog = SunriseInventoryCatalogFactory.CreateInventoryCatalog("skip", items, packs, SProtoMan, sawmill);

            Assert.Multiple(() =>
            {
                Assert.That(catalog.Items.Select(item => item.Id), Is.EqualTo(new[] { PinItem, HatItem }));
                Assert.That(catalog.Packs.Select(pack => pack.Id), Is.EqualTo(new[] { "test:pack" }));
                Assert.That(catalog.TryGetEquipment(PinPrototype, out var pin) && pin.Id == PinItem, Is.True);

                // Прототип ищется среди прототипов своего вида.
                Assert.That(SunriseInventoryCatalogFactory.HasPrototype(SponsorInventoryItemKind.Equipment, PinPrototype, SProtoMan), Is.True);
                Assert.That(SunriseInventoryCatalogFactory.HasPrototype(SponsorInventoryItemKind.Species, PinPrototype, SProtoMan), Is.False);
            });
        });
    }

    private void OnClientPurchaseResult(SponsorInventoryPurchaseResult result)
    {
        _clientResults.Add(result);
    }

    /// <summary>
    /// Подставляет серверной системе источник данных с записями владения подключённого игрока.
    /// </summary>
    private Task<FakeInventoryManager> InstallManager(params SponsorInventoryEntry[] entries)
    {
        return InstallManager([], entries);
    }

    private async Task<FakeInventoryManager> InstallManager(
        SponsorInventoryPackInfo[] packs,
        params SponsorInventoryEntry[] entries)
    {
        var user = User;
        FakeInventoryManager? fake = null;
        await Server.WaitPost(() =>
        {
            var sawmill = Server.ResolveDependency<ILogManager>().GetSawmill("test.sponsor_inventory");

            // Версия уникальна, иначе клиент из пула оставил бы каталог предыдущего теста.
            var catalog = SunriseInventoryCatalogFactory.CreateInventoryCatalog(
                $"test-{Guid.NewGuid():N}",
                CreateItems(),
                packs,
                SProtoMan,
                sawmill);
            fake = new FakeInventoryManager(catalog);
            fake.SetEntries(user, entries);
            _serverInventory.SetInventoryManager(fake);
        });

        Assert.That(fake, Is.Not.Null);
        Assert.That(fake!.Catalog.Items.Count, Is.EqualTo(2));
        return fake;
    }

    private async Task RequestInventory(FakeInventoryManager fake)
    {
        // Сервер отвечает на запрос не чаще раза в секунду, а лобби уже могло отправить свой.
        for (var attempt = 0; attempt < 20 && !HasCatalog(fake); attempt++)
        {
            await Client.WaitPost(() => _clientInventory.RequestInitialData());
            await RunTicksSync(10);
        }

        Assert.That(HasCatalog(fake), Is.True, "Client did not receive sponsor inventory data.");
    }

    private bool HasCatalog(FakeInventoryManager fake)
    {
        return _clientInventory.HasInventoryData && _clientInventory.Catalog.Version == fake.Catalog.Version;
    }

    private async Task SendPurchase(string? itemId, string key, string? packId = null)
    {
        await Client.WaitPost(() => _clientInventory.PurchaseInventoryItem(itemId, packId, key));
    }

    private async Task WaitFor(Func<bool> condition)
    {
        for (var tick = 0; tick < 300 && !condition(); tick++)
        {
            await RunTicksSync(1);
        }

        Assert.That(condition(), Is.True, "Condition was not reached in time.");
    }

    private async Task<bool> SaveLayout(SunriseInventoryProfile layout)
    {
        Task<bool>? save = null;
        await Server.WaitPost(() => save = _serverInventory.TrySetInventoryProfileAsync(ServerSession!, 0, layout));
        await WaitFor(() => save!.IsCompleted);
        return await save!;
    }

    private async Task<EntityUid> SpawnWithPinLayout(bool expireBeforeSpawn)
    {
        var ticker = Server.System<GameTicker>();
        await Server.WaitPost(() => Server.CfgMan.SetCVar(CCVars.GameMap, Map));
        Assert.That(ticker.RunLevel, Is.EqualTo(GameRunLevel.PreRoundLobby));

        await UseDefaultCharacter();

        var fake = await InstallManager(Entry("entry-1", PinItem, expiresAt: TestNow.AddHours(1)));

        var layout = new SunriseInventoryProfile();
        layout.Global.SlotItems[NeckSlot] = PinItem;
        Assert.That(await SaveLayout(layout), Is.True);
        await WaitFor(() => _clientInventory.GetInventoryProfile(0).Global.SlotItems.ContainsKey(NeckSlot));

        // Раскладка сохранена с предметом; срок записи истекает уже после сохранения.
        if (expireBeforeSpawn)
            await Server.WaitPost(() => fake.Now = TestNow.AddHours(2));

        await Server.WaitPost(() =>
        {
            ticker.ToggleReadyAll(true);
            ticker.StartRound();
        });
        await RunTicksSync(10);

        var mob = ServerSession!.AttachedEntity;
        Assert.That(mob, Is.Not.Null);
        return mob!.Value;
    }

    private async Task UseDefaultCharacter()
    {
        var preferences = Server.ResolveDependency<IServerPreferencesManager>();

        // Персонаж по умолчанию вместо случайного; первый вызов нужен, чтобы пара сбросила профиль после теста.
        var user = User;
        await Pair.SetJobPriorities((Passenger, JobPriority.High));
        await Server.WaitPost(() => preferences.SetProfile(user, 0, new HumanoidCharacterProfile()).Wait());
    }

    private async Task FinishRound()
    {
        // Раскладка лежит в базе данных сервера из пула, после теста её там быть не должно.
        Assert.That(await SaveLayout(new SunriseInventoryProfile()), Is.True);
        await Server.WaitPost(() => Server.System<GameTicker>().RestartRound());
    }

    private string? GetSlotPrototype(EntityUid mob, string slot)
    {
        return Server.System<InventorySystem>().TryGetSlotEntity(mob, slot, out var item)
            ? SEntMan.GetComponent<MetaDataComponent>(item.Value).EntityPrototype?.ID
            : null;
    }

    private static SponsorInventoryItemInfo[] CreateItems()
    {
        return
        [
            new SponsorInventoryItemInfo
            {
                Id = PinItem,
                Kind = SponsorInventoryItemKind.Equipment,
                Prototype = PinPrototype,
                Purchasable = true,
                Price = 1,
            },
            new SponsorInventoryItemInfo
            {
                Id = HatItem,
                Kind = SponsorInventoryItemKind.Equipment,
                Prototype = HatPrototype,
                Purchasable = true,
                Price = 1,
                Usage = new SponsorInventoryUsageInfo
                {
                    Departments = ["Engineering"],
                    ExcludeJobs = [Assistant],
                },
            },
        ];
    }

    private static SponsorInventoryEntry Entry(
        string id,
        string itemId,
        SponsorInventoryEntryStatus status = SponsorInventoryEntryStatus.Active,
        DateTime? expiresAt = null)
    {
        return new SponsorInventoryEntry
        {
            Id = id,
            ItemId = itemId,
            Source = SponsorInventoryEntrySource.Purchase,
            OwnershipType = expiresAt == null
                ? SponsorInventoryOwnershipType.Permanent
                : SponsorInventoryOwnershipType.UntilDate,
            Status = status,
            Scope = SponsorInventoryEntryScope.Projects,
            ExpiresAt = expiresAt,
            GrantedAt = TestNow.AddDays(-1),
        };
    }

    private static SponsorInventoryPurchaseResult Success(string entryId, string itemId, int balance)
    {
        return new SponsorInventoryPurchaseResult
        {
            Success = true,
            Entries = [Entry(entryId, itemId)],
            OperationId = Guid.NewGuid().ToString(),
            Balance = balance,
            Revision = "rev-2",
        };
    }

    /// <summary>
    /// Подставной источник каталога и владения: ответы на покупки задаёт тест, часы управляются вручную.
    /// </summary>
    private sealed class FakeInventoryManager : IServerSponsorInventoryManager
    {
        private readonly Dictionary<NetUserId, SponsorInventoryOwnership> _ownerships = new();

        public readonly List<SponsorInventoryPurchaseRequest> PurchaseRequests = new();
        public readonly Queue<SponsorInventoryPurchaseResult> PurchaseResults = new();
        public TaskCompletionSource<SponsorInventoryPurchaseResult>? PendingPurchase;
        public DateTime Now = TestNow;
        public int Balance = 100;
        public int RefreshCount;

        public SponsorInventoryCatalog Catalog { get; }

        public event Action<NetUserId>? InventoryChanged;

        public FakeInventoryManager(SponsorInventoryCatalog catalog)
        {
            Catalog = catalog;
        }

        public void SetEntries(NetUserId userId, params SponsorInventoryEntry[] entries)
        {
            _ownerships[userId] = new SponsorInventoryOwnership(Catalog, entries, () => Now);
        }

        public void RaiseInventoryChanged(NetUserId userId)
        {
            InventoryChanged?.Invoke(userId);
        }

        public bool TryGetOwnership(NetUserId userId, [NotNullWhen(true)] out SponsorInventoryOwnership? ownership)
        {
            return _ownerships.TryGetValue(userId, out ownership);
        }

        public bool TryGetAccount(NetUserId userId, out SponsorInventoryAccount account)
        {
            account = new SponsorInventoryAccount(0, Balance, "rev-1");
            return _ownerships.ContainsKey(userId);
        }

        public ValueTask<bool> RefreshAsync(NetUserId userId, CancellationToken cancel)
        {
            RefreshCount++;
            return ValueTask.FromResult(_ownerships.ContainsKey(userId));
        }

        public ValueTask<SponsorInventoryPurchaseResult> PurchaseAsync(
            NetUserId userId,
            SponsorInventoryPurchaseRequest request,
            CancellationToken cancel)
        {
            PurchaseRequests.Add(request);

            if (PendingPurchase is { } pending)
            {
                PendingPurchase = null;
                return new ValueTask<SponsorInventoryPurchaseResult>(CompleteLaterAsync(userId, pending.Task));
            }

            var result = PurchaseResults.Count > 0
                ? PurchaseResults.Dequeue()
                : SponsorInventoryPurchaseResult.Failed(SponsorInventoryPurchaseError.Timeout);
            Apply(userId, result);
            return ValueTask.FromResult(result);
        }

        private async Task<SponsorInventoryPurchaseResult> CompleteLaterAsync(
            NetUserId userId,
            Task<SponsorInventoryPurchaseResult> pending)
        {
            var result = await pending;
            Apply(userId, result);
            return result;
        }

        // Как и настоящая реализация, при успехе дополняет собственный снимок.
        private void Apply(NetUserId userId, SponsorInventoryPurchaseResult result)
        {
            if (!result.Success || !_ownerships.TryGetValue(userId, out var ownership))
                return;

            _ownerships[userId] = ownership.WithEntries(result.Entries);
            if (result.Balance is { } balance)
                Balance = balance;
        }
    }
}
