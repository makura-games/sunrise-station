#nullable enable
using System.Linq;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.IntegrationTests.Tests._Sunrise.Helpers;
using Content.Server._Sunrise.Salvage;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Stacks;

namespace Content.IntegrationTests.Tests._Sunrise.Salvage;

/// <summary>
/// Куда попадают выданные тикеты.
/// </summary>
[TestOf(typeof(SalvageTicketRewardSystem))]
public sealed class SalvageTicketRewardTest : SurfaceFixture
{
    private const string Ticket = "SalvageTicket";
    private const string Item = "Crowbar";

    [SidedDependency(Side.Server)] private readonly SalvageTicketRewardSystem _tickets = default!;
    [SidedDependency(Side.Server)] private readonly SharedHandsSystem _hands = default!;

    [Test]
    public async Task TicketsAreMergedInHands()
    {
        var player = await AddPlayer(0, 0);

        await Server.WaitAssertion(() =>
        {
            _tickets.Give(player, 20);
            _tickets.Give(player, 100);

            Assert.That(CountTickets(player), Is.EqualTo(120));
            Assert.That(_hands.EnumerateHeld(player).Count(), Is.EqualTo(1), "The second hand must stay free");
        });
    }

    [Test]
    public async Task FullHandsLeaveTicketsAtFeet()
    {
        var player = await AddPlayer(3, 4);

        await Server.WaitAssertion(() =>
        {
            while (_hands.GetEmptyHandCount(player) > 0)
            {
                Assert.That(_hands.TryPickupAnyHand(player, SSpawnAtPosition(Item, At(3, 4))), Is.True);
            }

            _tickets.Give(player, 50);

            var tickets = Find(Ticket).Single();
            Assert.That(SComp<StackComponent>(tickets).Count, Is.EqualTo(50));
            Assert.That(CountTickets(player), Is.Zero);
            Assert.That(GetTile(tickets), Is.EqualTo(GetTile(player)));
        });
    }

    [Test]
    public async Task NothingIsGivenInVain()
    {
        var player = await AddPlayer(0, 0);

        await Server.WaitAssertion(() =>
        {
            _tickets.Give(player, 0);
            _tickets.Give(player, -20);

            // Награду раздают по списку, а в нём может оказаться уже удалённый игрок
            SDeleteNow(player);
            _tickets.Give(player, 20);

            Assert.That(Find(Ticket), Is.Empty);
        });
    }
}
