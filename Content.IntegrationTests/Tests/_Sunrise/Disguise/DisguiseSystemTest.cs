#nullable enable
using System.Linq;
using Content.Shared.Lock;
using Content.Shared.Storage;
using Robust.Client.GameObjects;
using Robust.Shared.Map;
using Content.Shared._Sunrise.Disguise;
using Content.Shared.Buckle.Components;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._Sunrise.Disguise;

[TestFixture]
public sealed class DisguiseSystemTest
{
    private static readonly (string Original, string Mask)[] ConfiguredDisguiseCases =
    [
        ("SunriseAltarCredence", "PottedPlant0"),
        ("SunriseAltarCredence", "Chair"),
        ("SunriseAltarCredence", "Stool"),
        ("SunriseAltarCredence", "GrilleBroken"),
        ("SunriseRatvarWorkshop", "LockerSteel"),
        ("SunriseRatvarWorkshop", "Bookshelf"),
        ("SunriseCogscarabFabricator", "Bookshelf"),
        ("SunriseCogscarabFabricator", "LockerSteel"),
        ("SunriseClockworkSlab", "PlushieHuman"),
        ("SunriseClockworkSlab", "PlushieMoth"),
        ("SunriseClockworkSlab", "PlushieVox"),
        ("SunriseClockworkSlab", "PlushieSlime"),
    ];

    [TestCase("SunriseRatvarWorkshop")]
    [TestCase("SunriseCogscarabFabricator")]
    public async Task ClosedLockerLayers(string prototype)
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true });
        var client = pair.Client;
        await client.WaitAssertion(() =>
        {
            var em = client.EntMan;
            var appearance = client.System<AppearanceSystem>();
            var locker = em.SpawnEntity("LockerSteel", MapCoordinates.Nullspace);
            var expected = em.GetComponent<SpriteComponent>(locker);
            appearance.SetData(locker, StorageVisuals.Open, false);
            appearance.SetData(locker, LockVisuals.Locked, true);
            appearance.OnChangeData(locker, expected);

            var target = em.SpawnEntity(prototype, MapCoordinates.Nullspace);
            var sprite = em.GetComponent<SpriteComponent>(target);
            var original = sprite.AllLayers.Where(l => l.Visible).ToArray();
            var count = sprite.AllLayers.Count();
            appearance.SetData(target, DisguiseVisuals.PrototypeId, "LockerSteel");
            appearance.SetData(target, DisguiseVisuals.Disguised, true);
            appearance.OnChangeData(target, sprite);
            appearance.OnChangeData(target, sprite);

            var layers = expected.AllLayers.Where(l => l.Visible).ToArray();
            Assert.That(layers, Has.Length.EqualTo(3));
            Assert.That(sprite.AllLayers.Where(l => l.Visible).Select(l => (l.ActualRsi, l.RsiState)),
                Is.EqualTo(layers.Select(l => (l.ActualRsi, l.RsiState))));

            appearance.SetData(target, DisguiseVisuals.Disguised, false);
            appearance.OnChangeData(target, sprite);
            Assert.That(sprite.AllLayers.Count(), Is.EqualTo(count));
            Assert.That(sprite.AllLayers.Where(l => l.Visible), Is.EqualTo(original));
            em.DeleteEntity(target);
            em.DeleteEntity(locker);
        });
        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task DisguiseRejectsInvalidMaskAndRestoresPrototypeAndNameOnReveal()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var disguise = server.System<DisguiseSystem>();
        var map = await pair.CreateTestMap();
        var results = new (string Original, string Mask, bool RejectedInvalid, bool Cycle1Disguised, string? Cycle1Proto, bool Cycle1Revealed, string Cycle1Name, bool Cycle2Disguised, bool Cycle2Revealed, string ExpectedName)[ConfiguredDisguiseCases.Length];

        await server.WaitPost(() =>
        {
            for (var i = 0; i < ConfiguredDisguiseCases.Length; i++)
            {
                var (original, mask) = ConfiguredDisguiseCases[i];
                var target = em.SpawnEntity(original, map.GridCoords);
                var meta = em.GetComponent<MetaDataComponent>(target);
                var expectedName = meta.EntityName;
                var rejectedInvalid = !disguise.TryDisguise(target, "ChairWood");
                var c1Disguised = disguise.TryDisguise(target, mask);
                var c1Proto = meta.EntityPrototype?.ID;
                var c1Revealed = disguise.TryRevealDisguise(target);
                var c1Name = meta.EntityName;
                var c2Disguised = disguise.TryDisguise(target, mask);
                var c2Revealed = disguise.TryRevealDisguise(target);
                results[i] = (original, mask, rejectedInvalid, c1Disguised, c1Proto, c1Revealed, c1Name, c2Disguised, c2Revealed, expectedName);
                em.DeleteEntity(target);
            }
        });

        await server.WaitAssertion(() =>
        {
            foreach (var r in results)
            {
                Assert.That(r.RejectedInvalid, Is.True, $"{r.Original} -> ChairWood");
                Assert.That(r.Cycle1Disguised, Is.True, $"{r.Original} -> {r.Mask} (cycle 1)");
                Assert.That(r.Cycle1Proto, Is.EqualTo(r.Original), $"{r.Original} prototype changed");
                Assert.That(r.Cycle1Revealed, Is.True, $"{r.Original} reveal (cycle 1)");
                Assert.That(r.Cycle1Name, Is.EqualTo(r.ExpectedName), $"{r.Original} name (cycle 1)");
                Assert.That(r.Cycle2Disguised, Is.True, $"{r.Original} -> {r.Mask} (cycle 2)");
                Assert.That(r.Cycle2Revealed, Is.True, $"{r.Original} reveal (cycle 2)");
            }
        });

        await pair.CleanReturnAsync();
    }

    [Test]
    public async Task DisguiseAndRevealPreserveOriginalStrapEnabledState()
    {
        await using var pair = await PoolManager.GetServerClient();
        var server = pair.Server;
        var em = server.EntMan;
        var disguise = server.System<DisguiseSystem>();
        var map = await pair.CreateTestMap();
        EntityUid chair = default;
        var disguised = false;
        var revealed = false;

        await server.WaitPost(() =>
        {
            chair = em.SpawnEntity("ChairWood", map.GridCoords);
            em.EnsureComponent<DisguisableComponent>(chair).DisguisePrototypes.Add("TableBrass");
            disguised = disguise.TryDisguise(chair, "TableBrass");
        });

        await server.WaitAssertion(() =>
        {
            Assert.That(disguised, Is.True);
            Assert.That(em.GetComponent<StrapComponent>(chair).Enabled, Is.False);
        });

        await server.WaitPost(() => revealed = disguise.TryRevealDisguise(chair));

        await server.WaitAssertion(() =>
        {
            Assert.That(revealed, Is.True);
            Assert.That(em.GetComponent<StrapComponent>(chair).Enabled, Is.True);
        });

        await pair.CleanReturnAsync();
    }
}
