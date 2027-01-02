#nullable enable annotations
using System.Linq;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.IntegrationTests.Tests.Interaction;
using Content.Server._Sunrise.Combat.MartialArts.Components;
using Content.Server.Mind;
using Content.Server.Roles;
using Content.Shared._Sunrise.Combat.MartialArts.Components;
using Content.Shared._Sunrise.Combat.MartialArts.Systems;
using Content.Shared.Implants;
using Content.Shared.Inventory;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Store;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._Sunrise.Combat;

public sealed class MartialKnowledgeTest : InteractionTest
{
    protected override string PlayerPrototype => "MobHuman";

    private async Task TransferScroll(EntityUid scroll, EntityUid otherReader)
    {
        var dropped = false;
        var pickedUp = false;
        await Server.WaitPost(() =>
        {
            dropped = HandSys.TryDrop(SPlayer, scroll);
            pickedUp = HandSys.TryPickupAnyHand(otherReader, scroll);
            InteractSys.UserInteraction(otherReader, SEntMan.GetComponent<TransformComponent>(scroll).Coordinates, scroll);
        });
        await Server.WaitAssertion(() =>
        {
            Assert.That(dropped, Is.True);
            Assert.That(pickedUp, Is.True);
        });
    }

    [TestPrototypes]
    private const string MartialRole = """
        - type: sunriseMartialMove
          id: SunriseTestBasicMove
          sequence: [Harm]
          effects: [!type:StaminaDamage { damage: 1 }]

        - type: sunriseMartialMove
          id: SunriseTestFullMove
          sequence: [Disarm]
          fullOnly: true
          effects: [!type:StaminaDamage { damage: 2 }]

        - type: sunriseMartialArt
          id: SunriseTestFirstArt
          rules: SunriseBaseRules
          name: sunrise-martial-test-style
          moves: [SunriseTestBasicMove, SunriseTestFullMove]

        - type: sunriseMartialArt
          id: SunriseTestSecondArt
          parent: SunriseTestFirstArt

        - type: sunriseMartialArt
          id: SunriseTestScrollArt
          parent: SunriseTestFirstArt

        - type: entity
          parent: BaseItem
          id: SunriseTestFirstManual
          components:
          - type: Sprite
            sprite: _Sunrise/Objects/Books/martial_arts_books.rsi
            state: judo
          - type: SunriseTeachMartialArt
            style: SunriseTestFirstArt
            remains: Ash

        - type: entity
          parent: SunriseTestFirstManual
          id: SunriseTestSecondManual
          components:
          - type: SunriseTeachMartialArt
            style: SunriseTestSecondArt

        - type: entity
          parent: SunriseTestFirstManual
          id: SunriseTestScroll
          components:
          - type: SunriseTeachMartialArt
            style: SunriseTestScrollArt
            learningSteps: 3
            stepDelayMin: 30
            stepDelayMax: 89

        - type: entity
          parent: SunriseTestFirstManual
          id: SunriseTestRestrictedManual
          components:
          - type: SunriseTeachMartialArt
            conditions: [!type:MobStateCondition { mobstate: Critical }]

        - type: entity
          parent: BaseMindRole
          id: SunriseTestMartialRole
          components:
          - type: SunriseGrantMartialArt
            style: SunriseTestSecondArt
            grantMode: Role
        """;

    [TestPrototypes]
    private const string AlternateCarpManual = """
        - type: entity
          parent: SunriseTestScroll
          id: SunriseTestScrollAlt
        """;

    [Test]
    public async Task RoleFollowsMind()
    {
        var first = await SpawnEntity("MobHuman", ToServer(TargetCoords));
        var second = await SpawnEntity("MobHuman", ToServer(TargetCoords));
        var minds = SEntMan.System<MindSystem>();
        EntityUid mind = default;
        await Server.WaitPost(() =>
        {
            mind = minds.CreateMind(null).Owner;
            minds.TransferTo(mind, first);
            SEntMan.System<RoleSystem>().MindAddRole(mind, "SunriseTestMartialRole", silent: true);
        });
        await Server.WaitAssertion(() => Assert.That(
            SEntMan.GetComponent<MartialKnowledgeComponent>(first).Active?.Id, Is.EqualTo("SunriseTestSecondArt")));
        await Server.WaitPost(() => minds.TransferTo(mind, second));
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.GetComponent<MartialKnowledgeComponent>(first).Active, Is.Null);
            Assert.That(SEntMan.GetComponent<MartialKnowledgeComponent>(second).Active?.Id, Is.EqualTo("SunriseTestSecondArt"));
        });
    }

    [Test]
    public async Task RoleDoesNotGrantToGhost()
    {
        var body = await SpawnEntity("MobHuman", ToServer(TargetCoords));
        var ghost = await SpawnEntity("MobObserver", ToServer(TargetCoords));
        var minds = SEntMan.System<MindSystem>();
        EntityUid mind = default;
        await Server.WaitPost(() =>
        {
            mind = minds.CreateMind(null).Owner;
            minds.TransferTo(mind, body);
            SEntMan.System<RoleSystem>().MindAddRole(mind, "SunriseTestMartialRole", silent: true);
        });
        await Server.WaitPost(() => minds.TransferTo(mind, ghost));
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.HasComponent<MartialKnowledgeComponent>(ghost), Is.False);
            Assert.That(SEntMan.GetComponent<MartialKnowledgeComponent>(body).Active, Is.Null);
        });
    }

    [Test]
    public async Task RoleAddedToDeadBodyActivatesAfterRevival()
    {
        var body = await SpawnEntity("MobHuman", ToServer(TargetCoords));
        var minds = SEntMan.System<MindSystem>();
        EntityUid mind = default;
        await Server.WaitPost(() =>
        {
            mind = minds.CreateMind(null).Owner;
            minds.TransferTo(mind, body);
            SEntMan.System<MobStateSystem>().ChangeMobState(body, MobState.Dead);
            SEntMan.System<RoleSystem>().MindAddRole(mind, "SunriseTestMartialRole", silent: true);
        });
        await Server.WaitAssertion(() =>
        {
            var knowledge = SEntMan.GetComponent<MartialKnowledgeComponent>(body);
            Assert.That(knowledge.Grants, Has.Count.EqualTo(1));
            Assert.That(knowledge.Active, Is.Null);
        });

        await Server.WaitPost(() => SEntMan.System<MobStateSystem>().ChangeMobState(body, MobState.Alive));
        await Server.WaitAssertion(() => Assert.That(
            SEntMan.GetComponent<MartialKnowledgeComponent>(body).Active?.Id, Is.EqualTo("SunriseTestSecondArt")));
    }

    [TestCase("BaseUplinkRadio20TC", "MindRoleTraitor", "Passenger", "SleepingCarp")]
    [TestCase("BaseUplinkRadio20TC", "MindRoleTraitor", "Chef", "SleepingCarp,CQCChef")]
    [TestCase("BaseUplinkRadio20TC", "MindRoleTraitor", "Mime", "SleepingCarp,MimeStunner,MimeWall")]
    [TestCase("BaseUplinkRadio40TC", "MindRoleNukeops", null, "CQC")]
    [TestCase("BaseUplinkRadio60TC", "MindRoleLoneops", null, "")]
    public async Task MartialUplinkOffers(string radio, string role, string? job, string offers)
    {
        await AddAtmosphere();
        var buyer = ToServer(await SpawnTarget("MobHuman"));
        var uplink = await SpawnEntity(radio, ToServer(TargetCoords));
        EntityUid mind = default;
        await Server.WaitPost(() =>
        {
            var minds = SEntMan.System<MindSystem>();
            mind = minds.CreateMind(null).Owner;
            minds.TransferTo(mind, buyer);
            var roles = SEntMan.System<RoleSystem>();
            if (job != null)
                roles.MindAddJobRole(mind, silent: true, jobPrototype: job);
            roles.MindAddRole(mind, role, silent: true);
        });
        await Server.WaitAssertion(() =>
        {
            const string prefix = "SunriseUplinkManual";
            var store = SEntMan.System<SharedStoreSystem>();
            var manuals = store.GetAllListings().Where(x => x.ID.StartsWith(prefix, StringComparison.Ordinal)).ToArray();
            var available = store.GetAvailableListings(mind, manuals, ["UplinkWeaponry", "UplinkJob"], uplink)
                .Select(x => x.ID[prefix.Length..]);
            Assert.That(available, Is.EquivalentTo(offers.Split(',', StringSplitOptions.RemoveEmptyEntries).Append("Capoeira")));
        });
    }

    [TestCase("SunriseManualPTSR", "SunrisePTSR")]
    [TestCase("SunriseManualCQC", "SunriseCQC")]
    [TestCase("SunriseManualSleepingCarp", "SunriseSleepingCarp")]
    [TestCase("SunriseManualCapoeira", "SunriseCapoeira")]
    [TestCase("SunriseManualKungFuDragon", "SunriseKungFuDragon")]
    [TestCase("SunriseManualNinjutsu", "SunriseNinjutsu")]
    [TestCase("SunriseManualKravMaga", "SunriseKravMaga")]
    [TestCase("SunriseManualBoxing", "SunriseBoxing")]
    [TestCase("SunriseJudoManual", "SunriseCorporateJudo")]
    [TestCase("SunriseTestFirstManual", "SunriseTestFirstArt")]
    [TestCase("SunriseTestSecondManual", "SunriseTestSecondArt")]
    public async Task ManualGrantsPermanentStyle(string manual, string style)
    {
        await AddAtmosphere();
        var book = ToServer(await PlaceInHands(manual));
        await UseInHand();
        await AwaitDoAfters();
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.Deleted(book), Is.True);
            var knowledge = SEntMan.GetComponent<MartialKnowledgeComponent>(SPlayer);
            Assert.That(knowledge.Active?.Id, Is.EqualTo(style));
            Assert.That(knowledge.Grants, Has.Count.EqualTo(1));
            Assert.That(knowledge.Grants[0].Source, Is.Null);
        });

        var other = ToServer(await PlaceInHands(manual == "SunriseTestFirstManual" ? "SunriseTestSecondManual" : "SunriseTestFirstManual"));
        await UseInHand();
        await AwaitDoAfters();
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.GetComponent<SunriseTeachMartialArtComponent>(other).Uses, Is.EqualTo(1));
            Assert.That(SEntMan.GetComponent<MartialKnowledgeComponent>(SPlayer).Active?.Id, Is.EqualTo(style));
        });
    }

    [Test]
    public async Task ConflictingTemporaryGrantActivatesWhenOtherSourceIsRemoved()
    {
        await AddAtmosphere();
        var gloves = await SpawnEntity("ClothingHandsGlovesColorBlue", ToServer(TargetCoords));
        var implant = await SpawnEntity("Crowbar", ToServer(TargetCoords));
        var inventory = SEntMan.System<InventorySystem>();
        await Server.WaitPost(() =>
        {
            SEntMan.AddComponent(gloves, new SunriseGrantMartialArtComponent
            {
                GrantMode = MartialGrantMode.Equipped,
                Style = "SunriseTestFirstArt",
                Slots = ["gloves"],
            });
            inventory.TryEquip(SPlayer, gloves, "gloves", force: true);
            SEntMan.AddComponent(implant, new SunriseGrantMartialArtComponent
            {
                GrantMode = MartialGrantMode.Implant,
                Style = "SunriseTestSecondArt",
            });
            var inserted = new ImplantImplantedEvent(implant, SPlayer);
            SEntMan.EventBus.RaiseLocalEvent(implant, ref inserted);
        });
        await Server.WaitAssertion(() =>
        {
            var knowledge = SEntMan.GetComponent<MartialKnowledgeComponent>(SPlayer);
            Assert.That(knowledge.Grants, Has.Count.EqualTo(2));
            Assert.That(knowledge.Active?.Id, Is.EqualTo("SunriseTestFirstArt"));
        });
        await Server.WaitPost(() => inventory.TryUnequip(SPlayer, "gloves", force: true));
        await Server.WaitAssertion(() =>
        {
            var knowledge = SEntMan.GetComponent<MartialKnowledgeComponent>(SPlayer);
            Assert.That(knowledge.Grants, Has.Count.EqualTo(1));
            Assert.That(knowledge.Active?.Id, Is.EqualTo("SunriseTestSecondArt"));
        });
    }

    [Test]
    public async Task TemporaryKnowledgeReturnsAfterRevival()
    {
        var source = await SpawnEntity("Crowbar", ToServer(TargetCoords));
        await Server.WaitPost(() =>
        {
            SEntMan.AddComponent(source, new SunriseGrantMartialArtComponent
            {
                GrantMode = MartialGrantMode.Implant,
                Style = "SunriseTestFirstArt",
            });
            var implanted = new ImplantImplantedEvent(source, SPlayer);
            SEntMan.EventBus.RaiseLocalEvent(source, ref implanted);
        });
        await Server.WaitAssertion(() => Assert.That(
            SEntMan.GetComponent<MartialKnowledgeComponent>(SPlayer).Active?.Id, Is.EqualTo("SunriseTestFirstArt")));

        await Server.WaitPost(() =>
        {
            SEntMan.System<MobStateSystem>().ChangeMobState(SPlayer, MobState.Dead);
        });
        await Server.WaitAssertion(() =>
        {
            var knowledge = SEntMan.GetComponent<MartialKnowledgeComponent>(SPlayer);
            Assert.That(knowledge.Grants, Has.Count.EqualTo(1));
            Assert.That(knowledge.Active, Is.Null);
        });

        await Server.WaitPost(() => SEntMan.System<MobStateSystem>().ChangeMobState(SPlayer, MobState.Alive));
        await Server.WaitAssertion(() => Assert.That(
            SEntMan.GetComponent<MartialKnowledgeComponent>(SPlayer).Active?.Id, Is.EqualTo("SunriseTestFirstArt")));
    }

    [Test]
    public async Task RemovingEquipmentRevokesOnlyItsGrant()
    {
        var gloves = await SpawnEntity("ClothingHandsGlovesColorBlue", ToServer(TargetCoords));
        var inventory = SEntMan.System<InventorySystem>();
        await Server.WaitPost(() =>
        {
            SEntMan.AddComponent(gloves, new SunriseGrantMartialArtComponent
            {
                GrantMode = MartialGrantMode.Equipped,
                Style = "SunriseTestFirstArt",
                Slots = ["gloves"],
            });
            inventory.TryEquip(SPlayer, gloves, "gloves", force: true);
        });
        await Server.WaitAssertion(() =>
        {
            var knowledge = SEntMan.GetComponent<MartialKnowledgeComponent>(SPlayer);
            Assert.That(knowledge.Active?.Id, Is.EqualTo("SunriseTestFirstArt"));
            Assert.That(knowledge.Grants[0].Source, Is.EqualTo(gloves));
        });
        await Server.WaitPost(() => inventory.TryUnequip(SPlayer, "gloves", force: true));
        await Server.WaitAssertion(() =>
        {
            var knowledge = SEntMan.GetComponent<MartialKnowledgeComponent>(SPlayer);
            Assert.That(knowledge.Grants, Is.Empty);
            Assert.That(knowledge.Active, Is.Null);
        });
    }

    [Test]
    public async Task RepeatedLessonDoesNotConsumeLastUse()
    {
        await AddAtmosphere();
        var book = ToServer(await PlaceInHands("SunriseTestFirstManual"));
        await Server.WaitPost(() => SEntMan.GetComponent<SunriseTeachMartialArtComponent>(book).Uses = 2);
        await UseInHand();
        await AwaitDoAfters();
        await UseInHand();
        await AwaitDoAfters();
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.GetComponent<SunriseTeachMartialArtComponent>(book).Uses, Is.EqualTo(1));
            Assert.That(SEntMan.GetComponent<MartialKnowledgeComponent>(SPlayer).Grants, Has.Count.EqualTo(1));
        });
    }

    [Test]
    public async Task FailedEntityConditionKeepsManualAndKnowledgeSlot()
    {
        await AddAtmosphere();
        var book = ToServer(await PlaceInHands("SunriseTestRestrictedManual"));
        await UseInHand();
        await AwaitDoAfters();
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.GetComponent<SunriseTeachMartialArtComponent>(book).Uses, Is.EqualTo(1));
            Assert.That(SEntMan.HasComponent<MartialKnowledgeComponent>(SPlayer), Is.False);
        });
    }

    [Test]
    public async Task CancelledLessonKeepsManual()
    {
        var book = ToServer(await PlaceInHands("SunriseTestFirstManual"));
        await UseInHand();
        await CancelDoAfters();
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.GetComponent<SunriseTeachMartialArtComponent>(book).Uses, Is.EqualTo(1));
            Assert.That(SEntMan.HasComponent<MartialKnowledgeComponent>(SPlayer), Is.False);
        });
    }

    [Test]
    public async Task LimitedImplantAndBook()
    {
        await AddAtmosphere();
        var implant = await SpawnEntity("Crowbar", ToServer(TargetCoords));
        await Server.WaitPost(() =>
        {
            SEntMan.AddComponent(implant, new SunriseGrantMartialArtComponent
            {
                Style = "SunriseTestFirstArt",
                GrantMode = MartialGrantMode.Implant,
                Restricted = true,
            });
            var ev = new ImplantImplantedEvent(implant, SPlayer);
            SEntMan.EventBus.RaiseLocalEvent(implant, ref ev);
        });

        var styles = SEntMan.System<SharedMartialPrototypeSystem>();
        await Server.WaitAssertion(() =>
        {
            Assert.That(styles.CanUseMove(SPlayer, "SunriseTestBasicMove"), Is.True);
            Assert.That(styles.CanUseMove(SPlayer, "SunriseTestFullMove"), Is.False);
        });

        await PlaceInHands("SunriseTestFirstManual");
        await UseInHand();
        await AwaitDoAfters();
        await Server.WaitPost(() =>
        {
            var ev = new ImplantRemovedEvent(implant, SPlayer);
            SEntMan.EventBus.RaiseLocalEvent(implant, ref ev);
        });
        await Server.WaitAssertion(() =>
        {
            Assert.That(styles.CanUseMove(SPlayer, "SunriseTestFullMove"), Is.True);
            Assert.That(SEntMan.GetComponent<MartialKnowledgeComponent>(SPlayer).Grants, Has.Count.EqualTo(1));
        });
    }

    [Test]
    public async Task ScrollRequiresSeparateReadings()
    {
        await AddAtmosphere();
        var scroll = ToServer(await PlaceInHands("SunriseTestScroll"));
        await Server.WaitPost(() =>
        {
            var book = SEntMan.GetComponent<SunriseTeachMartialArtComponent>(scroll);
            book.StepDelayMin = book.StepDelayMax = 0;
        });
        for (var i = 1; i < 3; i++)
        {
            await UseInHand();
            await AwaitDoAfters();
            await Server.WaitAssertion(() =>
            {
                var book = SEntMan.GetComponent<SunriseTeachMartialArtComponent>(scroll);
                Assert.That(book.Readers[SPlayer].Steps, Is.EqualTo(i));
                Assert.That(book.Uses, Is.EqualTo(1));
            });
        }
        await UseInHand();
        await AwaitDoAfters();
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.Deleted(scroll), Is.True);
            Assert.That(SEntMan.GetComponent<MartialKnowledgeComponent>(SPlayer).Active?.Id, Is.EqualTo("SunriseTestScrollArt"));
        });
    }

    [Test]
    public async Task CancellingLaterScrollReadingKeepsEarlierProgress()
    {
        await AddAtmosphere();
        var scroll = ToServer(await PlaceInHands("SunriseTestScroll"));
        await Server.WaitPost(() =>
        {
            var book = SEntMan.GetComponent<SunriseTeachMartialArtComponent>(scroll);
            book.StepDelayMin = book.StepDelayMax = 0;
            book.DoAfter = 0.1f;
        });

        for (var i = 0; i < 2; i++)
        {
            await UseInHand();
            await AwaitDoAfters();
        }

        await UseInHand();
        await CancelDoAfters();

        await Server.WaitAssertion(() =>
        {
            var book = SEntMan.GetComponent<SunriseTeachMartialArtComponent>(scroll);
            Assert.That(book.Readers[SPlayer].Steps, Is.EqualTo(2));
            Assert.That(book.Uses, Is.EqualTo(1));
            Assert.That(SEntMan.HasComponent<MartialKnowledgeComponent>(SPlayer), Is.False);
        });
    }

    [Test]
    public async Task ReaderAndBookProgressBelongsToReader()
    {
        await AddAtmosphere();
        var scroll = ToServer(await PlaceInHands("SunriseTestScroll"));
        await Server.WaitPost(() =>
        {
            var book = SEntMan.GetComponent<SunriseTeachMartialArtComponent>(scroll);
            book.LearningSteps = 2;
            book.StepDelayMin = book.StepDelayMax = 0;
            book.DoAfter = 0.1f;
        });
        await UseInHand();
        await AwaitDoAfters();

        var otherReader = await SpawnEntity("MobHuman", ToServer(TargetCoords).Offset(new System.Numerics.Vector2(0.5f, 0)));
        await TransferScroll(scroll, otherReader);
        await RunTicks(40);

        await Server.WaitAssertion(() =>
        {
            var book = SEntMan.GetComponent<SunriseTeachMartialArtComponent>(scroll);
            Assert.That(book.Readers[SPlayer].Steps, Is.EqualTo(1));
            Assert.That(book.Readers[otherReader].Steps, Is.EqualTo(1));
            Assert.That(SEntMan.HasComponent<MartialKnowledgeComponent>(otherReader), Is.False);
        });
    }

    [Test]
    public async Task BookProgressContinuesForAnotherReader()
    {
        await AddAtmosphere();
        var scroll = ToServer(await PlaceInHands("SunriseTestScroll"));
        await Server.WaitPost(() =>
        {
            var book = SEntMan.GetComponent<SunriseTeachMartialArtComponent>(scroll);
            book.ProgressScope = MartialProgressScope.Book;
            book.LearningSteps = 2;
            book.Uses = 2;
            book.SharedProgress = new(1, TimeSpan.Zero);
            book.DoAfter = 0.1f;
        });

        var otherReader = await SpawnEntity("MobHuman", ToServer(TargetCoords).Offset(new System.Numerics.Vector2(0.5f, 0)));
        await TransferScroll(scroll, otherReader);
        await RunTicks(40);

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.GetComponent<MartialKnowledgeComponent>(otherReader).Active?.Id,
                Is.EqualTo("SunriseTestScrollArt"));
            Assert.That(SEntMan.GetComponent<SunriseTeachMartialArtComponent>(scroll).SharedProgress,
                Is.EqualTo(default(MartialProgress)));
        });
    }

    [TestCase(MartialProgressScope.ReaderAndBook)]
    [TestCase(MartialProgressScope.Book)]
    [TestCase(MartialProgressScope.Reader)]
    public async Task ProgressDelayPausesWithItsStorageOwner(MartialProgressScope scope)
    {
        await AddAtmosphere();
        var scroll = ToServer(await PlaceInHands("SunriseTestScroll"));
        await Server.WaitPost(() =>
        {
            var book = SEntMan.GetComponent<SunriseTeachMartialArtComponent>(scroll);
            book.ProgressScope = scope;
            book.LearningSteps = 2;
            book.StepDelayMin = book.StepDelayMax = 30;
            book.DoAfter = 0.1f;
        });
        await UseInHand();
        await AwaitDoAfters();

        TimeSpan readyAt = default;
        await Server.WaitPost(() =>
        {
            var book = SEntMan.GetComponent<SunriseTeachMartialArtComponent>(scroll);
            readyAt = scope switch
            {
                MartialProgressScope.ReaderAndBook => book.Readers[SPlayer].ReadyAt,
                MartialProgressScope.Book => book.SharedProgress.ReadyAt,
                MartialProgressScope.Reader => SEntMan.GetComponent<MartialReaderComponent>(SPlayer).Courses.Values.Single().ReadyAt,
                _ => throw new ArgumentOutOfRangeException(nameof(scope), scope, null),
            };
        });

        var metadata = SEntMan.System<MetaDataSystem>();
        var timerOwner = scope == MartialProgressScope.Reader ? SPlayer : scroll;
        await Server.WaitPost(() => metadata.SetEntityPaused(timerOwner, true));
        await RunTicks(5);
        TimeSpan pausedTime = default;
        await Server.WaitPost(() =>
        {
            pausedTime = metadata.GetPauseTime(timerOwner);
            metadata.SetEntityPaused(timerOwner, false);
        });
        await Server.WaitAssertion(() =>
        {
            var book = SEntMan.GetComponent<SunriseTeachMartialArtComponent>(scroll);
            var progress = scope switch
            {
                MartialProgressScope.ReaderAndBook => book.Readers[SPlayer],
                MartialProgressScope.Book => book.SharedProgress,
                MartialProgressScope.Reader => SEntMan.GetComponent<MartialReaderComponent>(SPlayer).Courses.Values.Single(),
                _ => throw new ArgumentOutOfRangeException(nameof(scope), scope, null),
            };
            Assert.That(progress.ReadyAt, Is.EqualTo(readyAt + pausedTime));
        });
    }

    [Test]
    public async Task ReaderProgressDefaultsToPrototypeAndClearsAfterLearning()
    {
        await AddAtmosphere();
        var first = ToServer(await PlaceInHands("SunriseTestScroll"));
        await Server.WaitPost(() =>
        {
            var book = SEntMan.GetComponent<SunriseTeachMartialArtComponent>(first);
            book.ProgressScope = MartialProgressScope.Reader;
            book.LearningSteps = 2;
            book.StepDelayMin = book.StepDelayMax = 0;
            book.DoAfter = 0.1f;
        });
        await UseInHand();
        await AwaitDoAfters();

        var second = ToServer(await PlaceInHands("SunriseTestScrollAlt"));
        await Server.WaitPost(() =>
        {
            var book = SEntMan.GetComponent<SunriseTeachMartialArtComponent>(second);
            book.ProgressScope = MartialProgressScope.Reader;
            book.LearningSteps = 2;
            book.StepDelayMin = book.StepDelayMax = 0;
            book.DoAfter = 0.1f;
        });
        await UseInHand();
        await AwaitDoAfters();

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.GetComponent<MartialReaderComponent>(SPlayer).Courses, Has.Count.EqualTo(2));
            Assert.That(SEntMan.HasComponent<MartialKnowledgeComponent>(SPlayer), Is.False);
        });

        var third = ToServer(await PlaceInHands("SunriseTestScroll"));
        await Server.WaitPost(() =>
        {
            var book = SEntMan.GetComponent<SunriseTeachMartialArtComponent>(third);
            book.ProgressScope = MartialProgressScope.Reader;
            book.LearningSteps = 2;
            book.StepDelayMin = book.StepDelayMax = 0;
            book.DoAfter = 0.1f;
        });
        await UseInHand();
        await AwaitDoAfters();

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.GetComponent<MartialKnowledgeComponent>(SPlayer).Active?.Id,
                Is.EqualTo("SunriseTestScrollArt"));
            Assert.That(!SEntMan.HasComponent<MartialReaderComponent>(SPlayer)
                || SEntMan.GetComponent<MartialReaderComponent>(SPlayer).Courses.Count == 0, Is.True);
        });
    }

    [Test]
    public async Task ExplicitReaderProgressGroupSharesCourseAndClearsItOnCompletion()
    {
        await AddAtmosphere();
        var first = ToServer(await PlaceInHands("SunriseTestScroll"));
        await Server.WaitPost(() =>
        {
            var book = SEntMan.GetComponent<SunriseTeachMartialArtComponent>(first);
            book.ProgressScope = MartialProgressScope.Reader;
            book.ProgressGroup = "test-carp-course";
            book.LearningSteps = 2;
            book.StepDelayMin = book.StepDelayMax = 0;
            book.DoAfter = 0.1f;
        });
        await UseInHand();
        await AwaitDoAfters();

        var second = ToServer(await PlaceInHands("SunriseTestScrollAlt"));
        await Server.WaitPost(() =>
        {
            var book = SEntMan.GetComponent<SunriseTeachMartialArtComponent>(second);
            book.ProgressScope = MartialProgressScope.Reader;
            book.ProgressGroup = "test-carp-course";
            book.LearningSteps = 2;
            book.StepDelayMin = book.StepDelayMax = 0;
            book.DoAfter = 0.1f;
        });
        await UseInHand();
        await AwaitDoAfters();

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.GetComponent<MartialKnowledgeComponent>(SPlayer).Active?.Id,
                Is.EqualTo("SunriseTestScrollArt"));
            Assert.That(!SEntMan.HasComponent<MartialReaderComponent>(SPlayer)
                || SEntMan.GetComponent<MartialReaderComponent>(SPlayer).Courses.Count == 0, Is.True);
        });
    }

    [Test]
    public async Task ReaderProgressGroupKeepsDelayAcrossManuals()
    {
        await AddAtmosphere();
        var first = ToServer(await PlaceInHands("SunriseTestScroll"));
        await Server.WaitPost(() =>
        {
            var book = SEntMan.GetComponent<SunriseTeachMartialArtComponent>(first);
            book.ProgressScope = MartialProgressScope.Reader;
            book.ProgressGroup = "test-carp-cooldown";
            book.LearningSteps = 2;
            book.StepDelayMin = book.StepDelayMax = 30;
            book.DoAfter = 0.1f;
        });
        await UseInHand();
        await AwaitDoAfters();

        var second = ToServer(await PlaceInHands("SunriseTestScrollAlt"));
        await Server.WaitPost(() =>
        {
            var book = SEntMan.GetComponent<SunriseTeachMartialArtComponent>(second);
            book.ProgressScope = MartialProgressScope.Reader;
            book.ProgressGroup = "test-carp-cooldown";
            book.LearningSteps = 2;
            book.StepDelayMin = book.StepDelayMax = 30;
            book.DoAfter = 0.1f;
        });
        await UseInHand();

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.HasComponent<MartialKnowledgeComponent>(SPlayer), Is.False);
            Assert.That(SEntMan.GetComponent<MartialReaderComponent>(SPlayer).Courses.Values.Single().Steps, Is.EqualTo(1));
        });
    }

    [Test]
    public async Task FullLearningClearsRestrictedReaderProgress()
    {
        await AddAtmosphere();
        var limited = ToServer(await PlaceInHands("SunriseTestScroll"));
        await Server.WaitPost(() =>
        {
            var book = SEntMan.GetComponent<SunriseTeachMartialArtComponent>(limited);
            book.ProgressScope = MartialProgressScope.Reader;
            book.Restricted = true;
            book.LearningSteps = 2;
            book.StepDelayMin = book.StepDelayMax = 0;
            book.DoAfter = 0.1f;
        });
        await UseInHand();
        await AwaitDoAfters();

        var full = ToServer(await PlaceInHands("SunriseTestScroll"));
        await Server.WaitPost(() =>
        {
            var book = SEntMan.GetComponent<SunriseTeachMartialArtComponent>(full);
            book.ProgressScope = MartialProgressScope.Reader;
            book.LearningSteps = 1;
            book.DoAfter = 0.1f;
        });
        await UseInHand();
        await AwaitDoAfters();

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.GetComponent<MartialKnowledgeComponent>(SPlayer).Restricted, Is.False);
            Assert.That(!SEntMan.HasComponent<MartialReaderComponent>(SPlayer)
                || SEntMan.GetComponent<MartialReaderComponent>(SPlayer).Courses.Count == 0, Is.True);
        });
    }

    [Test]
    public async Task BookProgressIsSharedAndResetAfterSuccessfulLearning()
    {
        await AddAtmosphere();
        var scroll = ToServer(await PlaceInHands("SunriseTestScroll"));
        await Server.WaitPost(() =>
        {
            var book = SEntMan.GetComponent<SunriseTeachMartialArtComponent>(scroll);
            book.ProgressScope = MartialProgressScope.Book;
            book.LearningSteps = 2;
            book.Uses = 2;
            book.SharedProgress = new(1, TimeSpan.Zero);
            book.DoAfter = 0.1f;
        });
        await UseInHand();
        await AwaitDoAfters();

        await Server.WaitAssertion(() =>
        {
            var book = SEntMan.GetComponent<SunriseTeachMartialArtComponent>(scroll);
            Assert.That(book.SharedProgress, Is.EqualTo(default(MartialProgress)));
            Assert.That(SEntMan.GetComponent<MartialKnowledgeComponent>(SPlayer).Active?.Id,
                Is.EqualTo("SunriseTestScrollArt"));
        });
    }

    [Test]
    public async Task RemovingPartialBookClearsReaderTracking()
    {
        await AddAtmosphere();
        var scroll = ToServer(await PlaceInHands("SunriseTestScroll"));
        await Server.WaitPost(() =>
        {
            var book = SEntMan.GetComponent<SunriseTeachMartialArtComponent>(scroll);
            book.LearningSteps = 2;
            book.StepDelayMin = book.StepDelayMax = 0;
            book.DoAfter = 0.1f;
        });
        await UseInHand();
        await AwaitDoAfters();
        await Server.WaitPost(() => SEntMan.DeleteEntity(scroll));
        await RunTicks(2);

        await Server.WaitAssertion(() =>
            Assert.That(SEntMan.HasComponent<MartialReaderComponent>(SPlayer), Is.False));
    }

    [Test]
    public async Task RemovingReaderClearsBookTracking()
    {
        await AddAtmosphere();
        var scroll = ToServer(await PlaceInHands("SunriseTestScroll"));
        await Server.WaitPost(() =>
        {
            var book = SEntMan.GetComponent<SunriseTeachMartialArtComponent>(scroll);
            book.StepDelayMin = book.StepDelayMax = 0;
            book.DoAfter = 0.1f;
        });
        await UseInHand();
        await AwaitDoAfters();

        await Server.WaitPost(() => SEntMan.RemoveComponent<MartialReaderComponent>(SPlayer));

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.GetComponent<SunriseTeachMartialArtComponent>(scroll).Readers, Is.Empty);
            Assert.That(SEntMan.HasComponent<MartialReaderComponent>(SPlayer), Is.False);
        });
    }

    [Test]
    public async Task SuccessPopupCanBeDisabled()
    {
        await AddAtmosphere();
        var bookUid = ToServer(await PlaceInHands("SunriseTestFirstManual"));
        await Server.WaitPost(() =>
        {
            var book = SEntMan.GetComponent<SunriseTeachMartialArtComponent>(bookUid);
            book.Popup = null;
            book.DoAfter = 0.1f;
        });
        await UseInHand();
        await AwaitDoAfters();
        await Server.WaitAssertion(() => Assert.That(
            SEntMan.GetComponent<MartialKnowledgeComponent>(SPlayer).Active?.Id, Is.EqualTo("SunriseTestFirstArt")));
    }
}
