using Content.Client._Sunrise.Effects;
using Content.Shared._Sunrise.Effects;
using Robust.Client.GameObjects;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._Sunrise.Effects;

[TestFixture]
public sealed class SpriteTintTest
{
    /// <summary>Оттенок дожидается позднего Sprite и восстанавливает исходный цвет после снятия компонента.</summary>
    [Test]
    public async Task TintWaitsForLateSpriteAndRestoresColorOnRemoval()
    {
        await using var pair = await PoolManager.GetServerClient(new PoolSettings { Connected = true, Dirty = true });
        var client = pair.Client;
        var em = client.EntMan;
        var tintSystem = client.System<SunriseSpriteTintSystem>();
        var spriteSystem = client.System<SpriteSystem>();
        EntityUid entity = default;
        var original = Color.White.WithAlpha(0.5f);
        var tintColor = Color.Green;

        await client.WaitPost(() =>
        {
            entity = em.SpawnEntity(null, MapCoordinates.Nullspace);
            em.AddComponent<SunriseSpriteTintComponent>(entity).Color = tintColor;
            tintSystem.FrameUpdate(1f / 60);
            tintSystem.FrameUpdate(1f / 60);
        });

        await client.WaitAssertion(() =>
        {
            Assert.That(em.HasComponent<SpriteComponent>(entity), Is.False);
            Assert.That(em.GetComponent<SunriseSpriteTintComponent>(entity).OriginalColor, Is.Null);
        });

        await client.WaitPost(() =>
        {
            var sprite = em.AddComponent<SpriteComponent>(entity);
            spriteSystem.SetColor((entity, sprite), original);
            tintSystem.FrameUpdate(1f / 60);
        });

        await client.WaitAssertion(() =>
            Assert.That(em.GetComponent<SpriteComponent>(entity).Color, Is.EqualTo(tintColor.WithAlpha(original.A))));

        await client.WaitPost(() => em.RemoveComponent<SunriseSpriteTintComponent>(entity));

        await client.WaitAssertion(() =>
            Assert.That(em.GetComponent<SpriteComponent>(entity).Color, Is.EqualTo(original)));

        await client.WaitPost(() => em.DeleteEntity(entity));
        await pair.CleanReturnAsync();
    }
}
