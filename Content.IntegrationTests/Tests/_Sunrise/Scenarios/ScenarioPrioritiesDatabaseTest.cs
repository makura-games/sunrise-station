#nullable enable
using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server.Database;
using Content.Server.Preferences.Managers;
using Content.Shared.Preferences;
using Content.Shared.Roles;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Robust.Shared.Log;
using Robust.Shared.Maths;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.Manager;

namespace Content.IntegrationTests.Tests._Sunrise.Scenarios;

/// <summary>
/// Приоритеты ролей по сценариям в базе данных, созданной настоящими миграциями.
/// </summary>
[TestOf(typeof(ScenarioJob))]
public sealed class ScenarioPrioritiesDatabaseTest : GameTest
{
    // База хранит ID строками и прототипы не проверяет, поэтому самих сценариев здесь нет.
    private const string First = "SunriseTestDatabaseFirst";
    private const string Second = "SunriseTestDatabaseSecond";

    private static readonly ProtoId<JobPrototype> Engineer = "StationEngineer";
    private static readonly ProtoId<JobPrototype> Cargo = "CargoTechnician";

    [SidedDependency(Side.Server)] private readonly ILogManager _log = default!;
    [SidedDependency(Side.Server)] private readonly ISerializationManager _serialization = default!;
    [SidedDependency(Side.Server)] private readonly IServerPreferencesManager _preferences = default!;

    [Test]
    public async Task PrioritiesSurviveSaveAndLoad()
    {
        await using var connection = new SqliteConnection("Data Source=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<SqliteServerDbContext>().UseSqlite(connection).Options;
        var db = new ServerDbSqlite(
            () => options,
            true,
            Server.CfgMan,
            true,
            _log.GetSawmill("db.ops"),
            _serialization,
            false);

        var user = new NetUserId(Guid.NewGuid());
        var profile = new HumanoidCharacterProfile
            {
                // Цвет кожи по умолчанию меняется при округлении до hex.
                Appearance = new(Color.Azure, Color.Beige, new()),
            }
            .WithScenarioJobPriorities(First, new() { [Engineer] = JobPriority.High, [Cargo] = JobPriority.Low })
            .WithScenarioJobPriorities(Second, new() { [Cargo] = JobPriority.High });

        await db.InitPrefsAsync(user, profile);
        await AssertStored(db, user, profile);

        // Если старые строки не загружены вместе со слотом, повтор нарушит уникальный индекс.
        await db.SaveCharacterSlotAsync(user, profile, 0);
        await AssertStored(db, user, profile);

        // Высокий приоритет переходит к другой роли, а второй набор сбрасывают.
        profile = profile
            .WithScenarioJobPriorities(First, new() { [Engineer] = JobPriority.Medium, [Cargo] = JobPriority.High })
            .WithoutScenarioJobPriorities(Second);
        await db.SaveCharacterSlotAsync(user, profile, 0);
        await AssertStored(db, user, profile);

        // Профиль без наборов, как у всех игроков до обновления.
        profile = profile.WithoutScenarioJobPriorities(First);
        await db.SaveCharacterSlotAsync(user, profile, 0);
        await AssertStored(db, user, profile);
    }

    private async Task AssertStored(ServerDbSqlite db, NetUserId user, HumanoidCharacterProfile expected)
    {
        var stored = await db.GetPlayerPreferencesAsync(user);
        var loaded = ((ServerPreferencesManager) _preferences).ConvertProfiles(stored!.Profiles.Single());

        using (Assert.EnterMultipleScope())
        {
            Assert.That(
                loaded.SunriseProfile.ScenarioJobPriorities,
                Is.EqualTo(expected.SunriseProfile.ScenarioJobPriorities));
            Assert.That(loaded.MemberwiseEquals(expected), Is.True);
        }
    }
}
