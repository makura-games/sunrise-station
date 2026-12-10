#nullable enable
using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.Server.Administration.Managers;
using Content.Server.Database;
using Content.Shared._Sunrise.Administration;
using Content.Shared.Database;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Robust.Shared.Configuration;
using Robust.Shared.Localization;
using Robust.Shared.Log;
using Robust.Shared.Network;
using Robust.Shared.Serialization.Manager;

namespace Content.IntegrationTests.Tests._Sunrise.Administration;

[TestFixture]
public sealed class BanViolationCategoryDbTest : GameTest
{
    /// <summary>
    /// Строка подключения к пустой тестовой БД PostgreSQL. Без неё тест PostgreSQL пропускается.
    /// </summary>
    private const string PostgresConnectionVariable = "SUNRISE_TEST_POSTGRES_CONNECTION";

    public override PoolSettings PoolSettings => new() { Connected = false };

    [Test]
    public async Task SqliteStoresViolationCategories()
    {
        var builder = new DbContextOptionsBuilder<SqliteServerDbContext>();
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        builder.UseSqlite(connection);

        var db = new ServerDbSqlite(
            () => builder.Options,
            true,
            Server.ResolveDependency<IConfigurationManager>(),
            true,
            Server.ResolveDependency<ILogManager>().GetSawmill("db.ops"),
            Server.ResolveDependency<ISerializationManager>(),
            false);

        await AssertRoundTrip(db);
    }

    [Test]
    public async Task PostgresStoresViolationCategories()
    {
        var connectionString = Environment.GetEnvironmentVariable(PostgresConnectionVariable);
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            Assert.Ignore($"{PostgresConnectionVariable} is not set.");
            return;
        }

        var builder = new DbContextOptionsBuilder<PostgresServerDbContext>();
        builder.UseNpgsql(connectionString);

        var logs = Server.ResolveDependency<ILogManager>();
        var db = new ServerDbPostgres(
            builder.Options,
            connectionString,
            Server.ResolveDependency<IConfigurationManager>(),
            logs.GetSawmill("db.ops"),
            logs.GetSawmill("db.notify"),
            Server.ResolveDependency<ISerializationManager>());

        try
        {
            await AssertRoundTrip(db);
        }
        finally
        {
            db.Shutdown();
        }
    }

    [Test]
    public async Task BanManagerNormalizesViolationCategories()
    {
        var bans = Server.ResolveDependency<IBanManager>();
        var db = Server.ResolveDependency<IServerDbManager>();

        var mixed = await CreateServerBan(bans, db, ["harassment", "harassment", "sunrise_test_unknown", "major_grief"]);
        var empty = await CreateServerBan(bans, db, []);

        Assert.Multiple(() =>
        {
            Assert.That(mixed.ViolationCategories, Is.EqualTo(new[] { "harassment", "major_grief" }));
            Assert.That(empty.ViolationCategories, Is.EqualTo(new[] { BanViolationCategories.Other.Id }));
            Assert.That(bans.AreKnownViolationCategories(["harassment", "major_grief"], selectableOnly: true), Is.True);
            Assert.That(bans.AreKnownViolationCategories(["harassment", BanViolationCategories.Automatic.Id], selectableOnly: true), Is.False);
            Assert.That(bans.AreKnownViolationCategories(["harassment", "sunrise_test_unknown"]), Is.False);
            Assert.That(bans.AreKnownViolationCategories([]), Is.False);
        });
    }

    [Test]
    public async Task SyncWritesPrototypesToDatabase()
    {
        var bans = Server.ResolveDependency<IBanManager>();
        var db = Server.ResolveDependency<IServerDbManager>();
        var loc = Server.ResolveDependency<ILocalizationManager>();

        var expected = SProtoMan.EnumeratePrototypes<BanViolationCategoryPrototype>()
            .Select(category => new BanViolationCategoryRecord(
                category.ID,
                loc.GetString(category.Name),
                category.Order,
                category.Selectable))
            .ToArray();

        Assert.Multiple(() =>
        {
            Assert.That(expected, Is.Not.Empty);
            Assert.That(expected.Select(category => category.Title), Has.None.StartsWith("ban-violation-category-"));
            Assert.That(expected.Single(category => category.Id == BanViolationCategories.Automatic.Id).Selectable, Is.False);
        });

        // Справочник записан ещё при старте сервера.
        Assert.That(await db.GetBanViolationCategoriesAsync(), Is.EquivalentTo(expected));

        await db.SyncBanViolationCategoriesAsync(
        [
            new BanViolationCategoryRecord("sunrise_test_stale", "Stale", 1, true),
            new BanViolationCategoryRecord(BanViolationCategories.Other.Id, "Wrong", -5, false),
        ]);
        Assert.That(await db.GetBanViolationCategoriesAsync(), Has.Count.EqualTo(2));

        // Повторный вызов ничего не меняет: серверы одного проекта пишут в общую базу.
        for (var run = 0; run < 2; run++)
        {
            Task<bool>? sync = null;
            await Server.WaitPost(() => sync = bans.SyncViolationCategoriesAsync());
            for (var tick = 0; tick < 300 && !sync!.IsCompleted; tick++)
            {
                await Server.WaitRunTicks(1);
            }

            Assert.That(sync!.IsCompleted, Is.True);
            Assert.That(await sync, Is.True);
            Assert.That(await db.GetBanViolationCategoriesAsync(), Is.EquivalentTo(expected));
        }
    }

    private static async Task AssertRoundTrip(ServerDbBase db)
    {
        var userId = new NetUserId(Guid.NewGuid());
        // Порядок намеренно не алфавитный: категории должны вернуться в порядке выбора.
        string[] categories = ["major_grief", "harassment", "ban_evasion"];

        var categorized = await db.AddBanAsync(CreateBan(userId, categories));
        var legacy = await db.AddBanAsync(CreateBan(userId, []));

        var loadedCategorized = await db.GetBanAsync(categorized.Id!.Value);
        var loadedLegacy = await db.GetBanAsync(legacy.Id!.Value);
        var note = await db.GetBanAsNoteAsync(categorized.Id.Value);
        var history = await db.GetBansAsync(null, userId, null, null, true, BanType.Server);

        Assert.Multiple(() =>
        {
            Assert.That(categorized.ViolationCategories, Is.EqualTo(categories));
            Assert.That(loadedCategorized?.ViolationCategories, Is.EqualTo(categories));
            Assert.That(note?.ViolationCategories, Is.EqualTo(categories));
            Assert.That(history.Single(ban => ban.Id == categorized.Id).ViolationCategories, Is.EqualTo(categories));
            Assert.That(loadedLegacy, Is.Not.Null);
            Assert.That(loadedLegacy?.ViolationCategories, Is.Empty);
        });
    }

    private async Task<BanDef> CreateServerBan(IBanManager bans, IServerDbManager db, string[] categories)
    {
        var userId = new NetUserId(Guid.NewGuid());
        var info = new CreateServerBanInfo("Test ban");
        info.AddUser(userId, "sunrise_test_player");
        info.WithViolationCategories(categories);

        await Server.WaitPost(() => bans.CreateServerBan(info));

        // Бан пишется в БД асинхронно, без возможности дождаться вызова.
        for (var tick = 0; tick < 300; tick++)
        {
            var created = await db.GetBansAsync(null, userId, null, null, true, BanType.Server);
            if (created.Count > 0)
                return created.Single();

            await Server.WaitRunTicks(1);
        }

        Assert.Fail("Ban was not created.");
        return null!;
    }

    private static BanDef CreateBan(NetUserId userId, string[] categories)
    {
        return new BanDef(
            null,
            BanType.Server,
            [userId],
            [],
            [],
            DateTimeOffset.UtcNow,
            null,
            [],
            TimeSpan.Zero,
            "Test ban",
            NoteSeverity.High,
            null,
            null)
        {
            ViolationCategories = categories,
        };
    }
}
