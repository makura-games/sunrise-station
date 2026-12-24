#nullable enable
using System.Linq;
using Content.Client.UserInterface.Systems.Chat;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server._Sunrise.MapAnnouncements;
using Robust.Client.UserInterface;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests._Sunrise.Weather;

/// <summary>
/// Сообщение на карту доходит до человека без гарнитуры вдали от динамиков станции.
/// </summary>
[TestOf(typeof(MapAnnouncementSystem))]
public sealed class MapAnnouncementTest : GameTest
{
    private const string Text = "Map announcement test [color=red]text[/color]";
    private const string OtherText = "Map announcement test for nobody";
    private const string Sender = "Map announcement [bold]sender[/bold]";

    private static readonly EntProtoId Human = "MobHuman";

    [SidedDependency(Side.Client)] private readonly IUserInterfaceManager _ui = default!;
    [SidedDependency(Side.Server)] private readonly MapAnnouncementSystem _announcement = default!;
    [SidedDependency(Side.Server)] private readonly SharedMapSystem _map = default!;

    [Test]
    public async Task ReachesOnlyPlayersOnTheMap()
    {
        var map = await Pair.CreateTestMap();

        await Server.WaitAssertion(() =>
        {
            var player = SSpawnAtPosition(Human, map.GridCoords);
            Assert.That(Server.PlayerMan.SetAttachedEntity(ServerSession, player), Is.True);

            var otherMap = _map.CreateMap(out var otherMapId);
            _announcement.Announce(otherMapId, OtherText);
            SDeleteNow(otherMap);

            _announcement.Announce(map.MapId, Text, color: Color.Red);
            _announcement.Announce(map.MapId, Text, sender: Sender);
        });

        await RunUntilSynced();

        await Client.WaitAssertion(() =>
        {
            var history = _ui.GetUIController<ChatUIController>().History.Select(entry => entry.Msg).ToArray();
            var received = history.Where(message => message.Message == Text).ToArray();
            Assert.That(received, Has.Length.EqualTo(2));

            using (Assert.EnterMultipleScope())
            {
                // Разметка из текста должна дойти буквами, а не сработать
                Assert.That(FormattedMessage.RemoveMarkupPermissive(received[0].WrappedMessage), Is.EqualTo(Text));
                Assert.That(received[0].MessageColorOverride, Is.EqualTo(Color.Red));
                Assert.That(
                    FormattedMessage.RemoveMarkupPermissive(received[1].WrappedMessage),
                    Does.Contain(Sender).And.Contain(Text));
                Assert.That(history.Select(message => message.Message), Does.Not.Contain(OtherText));
            }
        });
    }
}
