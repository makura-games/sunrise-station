using System.Collections.Generic;
using System.Linq;
using Content.Server.Database;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Robust.Shared.Configuration;
using Robust.Shared.Log;
using Robust.Shared.Serialization.Manager;
using Robust.Shared.Network;
using ServerPlayerManager = Robust.Server.Player.IPlayerManager;
using SettingsMetricsSystem = Content.Server._Sunrise.Options.SettingsMetricsSystem;

namespace Content.IntegrationTests.Tests._Sunrise.Options;

[TestFixture, NonParallelizable]
public sealed class SettingsDatabaseTest
{
    [Test]
    public async Task NetworkSnapshotsSurviveDisconnectAndReconnect()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Fresh = true, Destructive = true });
        await pair.RunTicksSync(10);
        var database = pair.Server.ResolveDependency<IServerDbManager>();
        Guid userId = default;
        var username = string.Empty;
        await pair.Server.WaitPost(() =>
        {
            var session = pair.Server.ResolveDependency<ServerPlayerManager>().Sessions.Single();
            userId = session.UserId.UserId;
            username = session.Name;
        });
        var snapshot = await database.GetPlayerSettingsAsync(userId);
        for (var i = 0; i < 50 && snapshot == null; i++)
        {
            await pair.RunTicksSync(2);
            snapshot = await database.GetPlayerSettingsAsync(userId);
        }
        Assert.That(snapshot, Is.Not.Null);
        Assert.That(snapshot!.Values.Count, Is.EqualTo(Content.Shared._Sunrise.Options.SettingsMetricsCatalog.Settings.Length));
        Assert.That(snapshot.Values.Single(value => value.Setting == "input.binding.MoveUp").Value, Is.EqualTo("W"));

        await pair.Client.WaitPost(() => pair.Client.ResolveDependency<IClientNetManager>().ClientDisconnect("Settings test"));
        await pair.RunTicksSync(20);
        Assert.That(await database.GetPlayerSettingsAsync(userId), Is.Not.Null);
        var populations = await database.GetSettingsPopulationsAsync(DateTime.UtcNow - TimeSpan.FromDays(30));
        Assert.That(populations.Single(population => population.Population == "all").Players, Is.EqualTo(1));

        pair.Client.SetConnectTarget(pair.Server);
        await pair.Client.WaitPost(() =>
        {
            var client = pair.Client.ResolveDependency<Robust.Client.IBaseClient>();
            client.PlayerNameOverride = username;
            client.ConnectToServer(new System.Net.DnsEndPoint("localhost", 1212));
        });
        await pair.RunTicksSync(20);
        await pair.Server.WaitPost(() => pair.Server.System<SettingsMetricsSystem>().FlushPendingSettings());
        Assert.That((await database.GetPlayerSettingsAsync(userId))!.LastSeenUtc, Is.EqualTo(snapshot.LastSeenUtc));
        populations = await database.GetSettingsPopulationsAsync(DateTime.UtcNow - TimeSpan.FromDays(30));
        Assert.That(populations.Single(population => population.Population == "all").Players, Is.EqualTo(1));
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task LatestSnapshotsSurviveDatabaseRecreationAndExcludeStaleWrites()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = false });
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<SqliteServerDbContext>().UseSqlite(connection).Options;
        var cfg = pair.Server.ResolveDependency<IConfigurationManager>();
        var serialization = pair.Server.ResolveDependency<ISerializationManager>();
        var log = pair.Server.ResolveDependency<ILogManager>().GetSawmill("db.ops");
        var db = new ServerDbSqlite(() => options, true, cfg, true, log, serialization, false);
        var first = Guid.NewGuid();
        var second = Guid.NewGuid();
        var now = DateTime.UtcNow;

        Assert.That(await db.SavePlayerSettingsAsync(first, now,
            [new("tts.enabled", "false"), new("obsolete.setting", "custom")]), Is.True);
        Assert.That(await db.SavePlayerSettingsAsync(second, now - TimeSpan.FromDays(40),
            [new("tts.enabled", "true")]), Is.True);

        var populations = await db.GetSettingsPopulationsAsync(now - TimeSpan.FromDays(30));
        Assert.That(populations.Single(population => population.Population == "all").Players, Is.EqualTo(2));
        var active = populations.Single(population => population.Population == "active_30d");
        Assert.That(active.Players, Is.EqualTo(1));
        Assert.That(active.Counts.Single(count => count.Setting == "tts.enabled").Value, Is.EqualTo("false"));

        Assert.That(await db.SavePlayerSettingsAsync(first, now + TimeSpan.FromSeconds(1),
            [new("tts.enabled", "true")]), Is.True);
        Assert.That(await db.SavePlayerSettingsAsync(first, now,
            [new("tts.enabled", "false")]), Is.False);

        var heartbeat = now.AddMinutes(5);
        Assert.That(await db.TouchPlayerSettingsAsync(first, now, heartbeat), Is.False);
        Assert.That(await db.TouchPlayerSettingsAsync(first, now.AddSeconds(1), heartbeat), Is.True);
        Assert.ThrowsAsync<ArgumentException>(() => db.GetSettingsPopulationsAsync(now.ToLocalTime()));

        db.Shutdown();
        var reopened = new ServerDbSqlite(() => options, true, cfg, true, log, serialization, false);
        var saved = await reopened.GetPlayerSettingsAsync(first);
        Assert.That(saved, Is.Not.Null);
        Assert.That(saved!.Values, Has.Count.EqualTo(1));
        Assert.That(saved.Values.Single().Value, Is.EqualTo("true"));
        Assert.That(saved.LastSeenUtc, Is.EqualTo(heartbeat));
        Assert.That(saved.LastSeenUtc.Kind, Is.EqualTo(DateTimeKind.Utc));

        populations = await reopened.GetSettingsPopulationsAsync(now - TimeSpan.FromDays(30));
        var all = populations.Single(population => population.Population == "all");
        Assert.That(all.Players, Is.EqualTo(2));
        Assert.That(all.Counts.Single(count => count.Setting == "tts.enabled"),
            Is.EqualTo(new PlayerSettingCount("tts.enabled", "true", 2)));
        Assert.That(all.Counts.Any(count => count.Setting == "obsolete.setting"), Is.False);
        reopened.Shutdown();
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task SqliteMigrationOnlyAddsIsolatedTablesAndCanBeReapplied()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<SqliteServerDbContext>().UseSqlite(connection).Options;
        await using var context = new SqliteServerDbContext(options);
        var migrations = context.Database.GetMigrations().ToArray();
        Assert.That(migrations[^1], Does.EndWith("_SunrisePlayerSettingsTelemetry"));
        var migrator = context.GetService<IMigrator>();
        await migrator.MigrateAsync(migrations[^2]);
        var stable = await ReadSchema(connection);
        await migrator.MigrateAsync();
        var upgraded = await ReadSchema(connection);
        foreach (var (name, sql) in stable)
            Assert.That(upgraded[name], Is.EqualTo(sql), name);
        Assert.That(upgraded.Keys.Except(stable.Keys).Where(name => name.StartsWith("table:")),
            Is.EquivalentTo(new[] { "table:sunrise_player_setting", "table:sunrise_player_settings_snapshot" }));

        // Имитируем старую ветку: её таблицы продолжают читаться при наличии новых.
        Assert.That(await context.Player.CountAsync(), Is.Zero);
        await migrator.MigrateAsync(migrations[^2]);
        Assert.That(await ReadSchema(connection), Is.EquivalentTo(stable));
        await migrator.MigrateAsync();
        Assert.That(await ReadSchema(connection), Is.EquivalentTo(upgraded));
        Assert.That(context.Database.HasPendingModelChanges(), Is.False);
    }

    [Test]
    public void PostgresMigrationOnlyCreatesTelemetryTables()
    {
        var options = new DbContextOptionsBuilder<PostgresServerDbContext>()
            .UseNpgsql("Host=localhost;Database=settings_migration_validation").Options;
        using var context = new PostgresServerDbContext(options);
        var migrations = context.Database.GetMigrations().ToArray();
        Assert.That(migrations[^1], Does.EndWith("_SunrisePlayerSettingsTelemetry"));
        var sql = context.GetService<IMigrator>().GenerateScript(migrations[^2], migrations[^1]);
        Assert.That(sql, Does.Contain("CREATE TABLE sunrise_player_settings_snapshot"));
        Assert.That(sql, Does.Contain("CREATE TABLE sunrise_player_setting"));
        Assert.That(sql, Does.Not.Contain("ALTER TABLE"));
        Assert.That(sql, Does.Not.Contain("DROP TABLE"));
        Assert.That(context.Database.HasPendingModelChanges(), Is.False);
    }

    private static async Task<Dictionary<string, string>> ReadSchema(SqliteConnection connection)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT type, name, sql FROM sqlite_master WHERE name NOT LIKE 'sqlite_%' AND sql IS NOT NULL";
        await using var reader = await command.ExecuteReaderAsync();
        var result = new Dictionary<string, string>();
        while (await reader.ReadAsync())
            result.Add(reader.GetString(0) + ":" + reader.GetString(1), reader.GetString(2));
        return result;
    }
}
