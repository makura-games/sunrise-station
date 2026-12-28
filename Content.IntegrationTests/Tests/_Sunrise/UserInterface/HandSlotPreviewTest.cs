using System.Linq;
using Content.Client._Sunrise.UserInterface.Systems.Hands;
using Content.Client.UserInterface;
using Content.Client.UserInterface.Systems.Hands.Controls;
using Content.IntegrationTests.Fixtures;
using Content.Shared.Hands.Components;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._Sunrise.UserInterface;

public sealed class HandSlotPreviewTest : GameTest
{
    [Test]
    public async Task EmptyHandKeepsTintWhenHandsAreReordered()
    {
        var previews = Client.System<HandSlotPreviewSystem>();
        HandsContainer hands = null;
        HandButton button = null;
        EntityPrototypeView preview = null;
        EntityUid item = default;
        var tint = Color.DarkGray.WithAlpha(0.65f);

        try
        {
            await Client.WaitPost(() =>
            {
                hands = new HandsContainer();
                button = new HandButton("module", HandLocation.Functional);
                preview = button.Children.OfType<EntityPrototypeView>().Single();
                previews.ShowPreview(button, "Crowbar");
                hands.TryAddButton(button);
                Client.ResolveDependency<IUserInterfaceManager>().StateRoot.AddChild(hands);
            });
            await Client.WaitAssertion(() =>
            {
                Assert.That(preview.Entity, Is.Not.Null);
                Assert.That(preview.Modulate, Is.EqualTo(tint));
            });

            await Client.WaitPost(() =>
            {
                item = CEntMan.SpawnEntity("Crowbar", MapCoordinates.Nullspace);
                button.SetEntity(item);
            });
            await Client.WaitAssertion(() =>
            {
                Assert.That(button.Entity, Is.EqualTo(item));
                Assert.That(preview.Visible, Is.False);
            });

            await Client.WaitPost(() => previews.ShowPreview(button, "Crowbar"));
            await Client.WaitAssertion(() =>
            {
                Assert.That(button.Entity, Is.Null);
                Assert.That(((IEntityControl) button).UiEntity, Is.Null);
                Assert.That(CEntMan.EntityExists(item), Is.True);
                Assert.That(preview.Visible, Is.True);
                Assert.That(preview.Sprite?.Color, Is.EqualTo(Color.White));
            });

            await Client.WaitPost(() => hands.TryAddButton(new HandButton("other", HandLocation.Functional)));
            await Client.WaitAssertion(() =>
            {
                Assert.That(preview.Entity, Is.Not.Null);
                Assert.That(preview.Modulate, Is.EqualTo(tint));
            });
        }
        finally
        {
            await Client.WaitPost(() =>
            {
                hands?.Orphan();
                CEntMan.DeleteEntity(item);
            });
        }
    }
}
