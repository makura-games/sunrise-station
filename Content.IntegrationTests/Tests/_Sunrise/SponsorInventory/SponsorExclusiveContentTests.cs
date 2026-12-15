using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server._Sunrise.Research.Artifact.Effects.RandomTransformation;
using Content.Server._Sunrise.SponsorInventory;
using Content.Server.Holiday.Christmas;
using Content.Shared._Sunrise.SunriseCCVars;
using Content.Shared.Clothing.EntitySystems;
using Robust.Shared.ContentPack;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;
using YamlDotNet.RepresentationModel;

namespace Content.IntegrationTests.Tests._Sunrise.SponsorInventory;

/// <summary>
/// Проверяет, что эксклюзивные спонсорские вещи нельзя получить бесплатно: ни из прототипов, ни случайной выдачей,
/// ни созданием в обход спонсорского инвентаря.
/// </summary>
[TestFixture, NonParallelizable]
public sealed class SponsorExclusiveContentTests : GameTest
{
    private const string CategoryId = "SponsorExclusive";
    private const string ClassicCategoryId = "SponsorClassic";
    private const string OrdinaryItemId = "ClothingUniformJumpsuitColorGrey";
    private const string ExclusiveId = "SunriseTestSponsorExclusiveItem";
    private const string ChildId = "SunriseTestSponsorExclusiveChild";
    private static readonly EntProtoId TransformationEffect = "SunriseEffectRandomTransformation";

    [SidedDependency(Side.Server)] private readonly IResourceManager _resources = null!;
    [SidedDependency(Side.Server)] private readonly SharedChameleonClothingSystem _chameleon = null!;
    [SidedDependency(Side.Server)] private readonly RandomGiftSystem _gifts = null!;
    [SidedDependency(Side.Server)] private readonly ArtifactRandomTransformationSystem _transformation = null!;
    [SidedDependency(Side.Server)] private readonly SponsorExclusiveSpawnGuardSystem _spawnGuard = null!;

    public override PoolSettings PoolSettings => new() { Connected = false };

    [TestPrototypes]
    private const string Prototypes = """
        - type: entity
          id: SunriseTestSponsorExclusiveItem
          parent: ClothingUniformJumpsuitColorGrey
          categories: [SponsorExclusive]

        - type: entity
          id: SunriseTestSponsorExclusiveChild
          parent: SunriseTestSponsorExclusiveItem
        """;

    [Test]
    public async Task CategoriesStaySeparate()
    {
        await Server.WaitAssertion(() =>
        {
            var category = SProtoMan.Index<EntityCategoryPrototype>(CategoryId);
            Assert.That(category.Inheritable, Is.True);
            Assert.That(category.HideSpawnMenu, Is.True);
            Assert.That(IsExclusive(SProtoMan.Index<EntityPrototype>(ChildId)), Is.True, "Категория не наследуется потомком");

            Assert.Multiple(() =>
            {
                foreach (var prototype in ExclusivePrototypes())
                {
                    Assert.That(prototype.Categories.Any(c => c.ID == ClassicCategoryId), Is.False,
                        $"У {prototype.ID} обе спонсорские категории");
                    Assert.That(prototype.HideSpawnMenu, Is.True, $"Эксклюзивная вещь {prototype.ID} видна в меню спавна");
                }
            });
        });
    }

    [Test]
    public async Task FreeSourcesRejectExclusiveItems()
    {
        await Server.WaitAssertion(() =>
        {
            var effect = SProtoMan.Index(TransformationEffect);
            Assert.That(effect.TryComp(out ArtifactRandomTransformationComponent config, SEntMan.ComponentFactory), Is.True);
            var ordinary = SProtoMan.Index<EntityPrototype>(OrdinaryItemId);
            var pools = new[] { GiftPool("_possibleGiftsSafe"), GiftPool("_possibleGiftsUnsafe") };

            // Обычная вещь проходит все фильтры: иначе проверка ниже ничего бы не доказывала.
            Assert.That(_chameleon.IsValidTarget(ordinary), Is.True);
            Assert.That(_transformation.CanTransformInto((EntityUid.Invalid, config!), ordinary), Is.True);
            Assert.That(pools, Has.All.Contain(OrdinaryItemId));

            Assert.Multiple(() =>
            {
                foreach (var prototype in ExclusivePrototypes())
                {
                    Assert.That(_chameleon.IsValidTarget(prototype), Is.False, $"Хамелеон копирует {prototype.ID}");
                    Assert.That(_transformation.CanTransformInto((EntityUid.Invalid, config!), prototype), Is.False,
                        $"Артефакт создаёт {prototype.ID}");
                    Assert.That(pools, Has.None.Contain(prototype.ID), $"Подарки выдают {prototype.ID}");
                }

                foreach (var prototype in SProtoMan.EnumeratePrototypes<EntityPrototype>().Where(p => p.Categories.Any(c => c.ID == ClassicCategoryId)))
                {
                    Assert.That(_transformation.CanTransformInto((EntityUid.Invalid, config!), prototype), Is.False,
                        $"Артефакт создаёт классическую спонсорскую вещь {prototype.ID}");
                }
            });
        });
    }

    [Test]
    public async Task SpawnGuardDeletesExclusiveItemsOutsideInventory()
    {
        var map = await Pair.CreateTestMap();
        EntityUid direct = default, child = default, ordinary = default, allowed = default;

        await Server.WaitPost(() =>
        {
            direct = SEntMan.SpawnEntity(ExclusiveId, map.GridCoords);
            child = SEntMan.SpawnEntity(ChildId, map.GridCoords);
            ordinary = SEntMan.SpawnEntity(OrdinaryItemId, map.GridCoords);
            allowed = _spawnGuard.SpawnAllowed(ExclusiveId, map.GridCoords);
        });
        await Server.WaitRunTicks(1);

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.EntityExists(direct), Is.False, "Эксклюзив, созданный напрямую, не удалён");
            Assert.That(SEntMan.EntityExists(child), Is.False, "Потомок эксклюзива, созданный напрямую, не удалён");
            Assert.That(SEntMan.EntityExists(ordinary), Is.True, "Удалена обычная вещь");
            Assert.That(SEntMan.EntityExists(allowed), Is.True, "Удалена вещь, выданная спонсорским инвентарём");
        });

        await OverrideCVar(Side.Server, SunriseCCVars.SponsorExclusiveSpawnGuard, false, sync: false);
        EntityUid unguarded = default;
        await Server.WaitPost(() => unguarded = SEntMan.SpawnEntity(ExclusiveId, map.GridCoords));
        await Server.WaitRunTicks(1);
        await Server.WaitAssertion(() =>
            Assert.That(SEntMan.EntityExists(unguarded), Is.True, "Защита работает при выключенном CVar"));
    }

    [Test]
    public async Task PrototypesHaveNoExclusiveReferences()
    {
        HashSet<string> exclusiveIds = null!;
        await Server.WaitAssertion(() => exclusiveIds = ExclusivePrototypes().Select(p => p.ID).ToHashSet());

        var files = _resources.ContentFindFiles(new ResPath("/Prototypes"))
            .Where(p => p.Extension is "yml" or "yaml")
            .OrderBy(p => p.ToString())
            .ToArray();
        Assert.That(files, Is.Not.Empty);

        var violations = new List<string>();
        foreach (var file in files)
        {
            using var reader = _resources.ContentFileReadText(file);
            var stream = new YamlStream();
            stream.Load(reader);
            foreach (var document in stream.Documents)
            {
                foreach (var reference in SponsorExclusiveReferences.Find(document.RootNode, exclusiveIds))
                    violations.Add($"{file}: {reference}");
            }
        }

        Assert.That(violations, Is.Empty, string.Join('\n', violations));
    }

    private List<string> GiftPool(string fieldName)
    {
        // Проверяем реальные пулы целиком: случайная выдача не гарантировала бы обнаружения обхода.
        var field = typeof(RandomGiftSystem).GetField(fieldName, BindingFlags.Instance | BindingFlags.NonPublic);
        Assert.That(field, Is.Not.Null, $"Пул подарков {fieldName} переименован; обновите проверку");
        return (List<string>)field!.GetValue(_gifts)!;
    }

    private EntityPrototype[] ExclusivePrototypes()
    {
        var prototypes = SProtoMan.EnumeratePrototypes<EntityPrototype>().Where(IsExclusive).ToArray();
        Assert.That(prototypes, Is.Not.Empty, "Не загружены эксклюзивные спонсорские предметы");
        return prototypes;
    }

    private static bool IsExclusive(EntityPrototype prototype) => prototype.Categories.Any(c => c.ID == CategoryId);
}
