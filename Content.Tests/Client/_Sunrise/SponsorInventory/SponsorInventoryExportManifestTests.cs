using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Content.Client._Sunrise.SponsorInventory;
using Content.Sunrise.Interfaces.Shared;
using NUnit.Framework;

namespace Content.Tests.Client._Sunrise.SponsorInventory;

[TestFixture]
[TestOf(typeof(SponsorInventoryExportManifest))]
public sealed class SponsorInventoryExportManifestTests
{
    private static readonly DateTime ExportedAt = new(2026, 12, 9, 10, 30, 0, DateTimeKind.Utc);

    private static readonly Dictionary<string, string> JobTitles = new()
    {
        ["StationEngineer"] = "Инженер",
        ["Captain"] = "Капитан",
        ["Clown"] = "Клоун",
    };

    private static readonly Dictionary<string, string> DepartmentTitles = new()
    {
        ["Engineering"] = "Инженерный отдел",
    };

    [Test]
    public void ManifestKeepsAcceptedFormat()
    {
        var items = new[]
        {
            new SponsorInventoryExportManifestItem(
                "test:hat",
                SponsorInventoryItemKind.Equipment,
                "TestHat",
                "Шляпа \"Тест\"",
                "Строка\nвторая",
                "test_hat.png",
                false),
            new SponsorInventoryExportManifestItem(
                "test:theme",
                SponsorInventoryItemKind.GhostTheme,
                "MissingTheme",
                string.Empty,
                string.Empty,
                null,
                true),
        };

        var manifest = SponsorInventoryExportManifest.Build(
            "sunrise",
            "v7",
            ExportedAt,
            "ru-RU",
            128,
            items,
            new Dictionary<string, string> { ["StationEngineer"] = "Инженер", ["Captain"] = "Капитан" },
            new Dictionary<string, string> { ["Engineering"] = "Инженерный отдел" });

        const string expected = """
            {
              "formatVersion": 1,
              "project": "sunrise",
              "catalogVersion": "v7",
              "exportedAt": "2026-12-09T10:30:00Z",
              "locale": "ru-RU",
              "imageSize": 128,
              "items": [
                {
                  "id": "test:hat",
                  "kind": "equipment",
                  "prototype": "TestHat",
                  "name": "Шляпа \"Тест\"",
                  "description": "Строка\nвторая",
                  "image": "test_hat.png",
                  "prototypeMissing": false
                },
                {
                  "id": "test:theme",
                  "kind": "ghostTheme",
                  "prototype": "MissingTheme",
                  "name": "",
                  "description": "",
                  "image": null,
                  "prototypeMissing": true
                }
              ],
              "usageNames": {
                "jobs": {
                  "Captain": "Капитан",
                  "StationEngineer": "Инженер"
                },
                "departments": {
                  "Engineering": "Инженерный отдел"
                }
              }
            }

            """;

        Assert.That(manifest, Is.EqualTo(expected.ReplaceLineEndings("\n")));
    }

    [Test]
    public void ManifestWithoutRestrictionsHasEmptyUsageNames()
    {
        var manifest = SponsorInventoryExportManifest.Build(
            "sunrise",
            "v7",
            ExportedAt,
            "ru-RU",
            128,
            Array.Empty<SponsorInventoryExportManifestItem>(),
            new Dictionary<string, string>(),
            new Dictionary<string, string>());

        using var document = JsonDocument.Parse(manifest);
        var root = document.RootElement;
        var usageNames = root.GetProperty("usageNames");

        Assert.Multiple(() =>
        {
            Assert.That(root.GetProperty("formatVersion").GetInt32(), Is.EqualTo(1));
            Assert.That(root.GetProperty("items").GetArrayLength(), Is.Zero);
            Assert.That(usageNames.GetProperty("jobs").EnumerateObject().Count(), Is.Zero);
            Assert.That(usageNames.GetProperty("departments").EnumerateObject().Count(), Is.Zero);
        });
    }

    [Test]
    public void ManifestHasNoCommercialFields()
    {
        var manifest = SponsorInventoryExportManifest.Build(
            "sunrise",
            "v7",
            ExportedAt,
            "ru-RU",
            128,
            new[]
            {
                new SponsorInventoryExportManifestItem(
                    "test:hat",
                    SponsorInventoryItemKind.Equipment,
                    "TestHat",
                    "Hat",
                    string.Empty,
                    null,
                    false),
            },
            new Dictionary<string, string>(),
            new Dictionary<string, string>());

        using var document = JsonDocument.Parse(manifest);
        var itemFields = document.RootElement.GetProperty("items")[0].EnumerateObject().Select(field => field.Name);

        Assert.That(
            itemFields,
            Is.EqualTo(new[] { "id", "kind", "prototype", "name", "description", "image", "prototypeMissing" }));
    }

    [Test]
    public void UsageNamesCoverJobsExcludedJobsAndDepartments()
    {
        var items = new[]
        {
            Item(jobs: new[] { "StationEngineer", "Unknown" }, excludeJobs: new[] { "Clown" }),
            Item(jobs: new[] { "StationEngineer" }, departments: new[] { "Engineering", "Missing" }),
            Item(),
        };

        SponsorInventoryExportManifest.CollectUsageNames(
            items,
            id => JobTitles.GetValueOrDefault(id),
            id => DepartmentTitles.GetValueOrDefault(id),
            out var jobNames,
            out var departmentNames);

        Assert.Multiple(() =>
        {
            // Должность без прототипа в словарь не попадает; не упомянутая в ограничениях — тоже.
            Assert.That(jobNames, Is.EquivalentTo(new Dictionary<string, string>
            {
                ["StationEngineer"] = "Инженер",
                ["Clown"] = "Клоун",
            }));
            Assert.That(departmentNames, Is.EquivalentTo(new Dictionary<string, string>
            {
                ["Engineering"] = "Инженерный отдел",
            }));
        });
    }

    private static SponsorInventoryItemInfo Item(
        string[] jobs = null,
        string[] departments = null,
        string[] excludeJobs = null)
    {
        return new SponsorInventoryItemInfo
        {
            Id = "test:item",
            Kind = SponsorInventoryItemKind.Equipment,
            Prototype = "TestItem",
            Usage = new SponsorInventoryUsageInfo
            {
                Jobs = jobs ?? Array.Empty<string>(),
                Departments = departments ?? Array.Empty<string>(),
                ExcludeJobs = excludeJobs ?? Array.Empty<string>(),
            },
        };
    }
}
