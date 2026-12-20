using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Content.Server.Database;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using NUnit.Framework;

namespace Content.Tests._Sunrise.Options;

[TestFixture]
public sealed class SettingsTelemetryMigrationTest
{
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
        {
            Assert.That(upgraded[name], Is.EqualTo(sql), name);
        }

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
        {
            result.Add(reader.GetString(0) + ":" + reader.GetString(1), reader.GetString(2));
        }

        return result;
    }
}
