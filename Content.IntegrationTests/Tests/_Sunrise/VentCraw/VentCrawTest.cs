using Content.IntegrationTests.Fixtures;
using Content.Server._Sunrise.VentCraw;
using Content.Shared._Sunrise.VentCraw;
using Content.Shared._Sunrise.VentCraw.Components;
using Content.Shared.Movement.Components;
using Content.Shared.Movement.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._Sunrise.VentCraw;

public abstract class VentCrawTest : GameTest
{
    protected EntityUid Pipe(string prototype, int x, int y, double degrees = 0)
    {
        var map = TestMap!;
        var coords = new EntityCoordinates(map.Grid, x + 0.5f, y + 0.5f);
        Server.System<SharedMapSystem>().SetTile(map.Grid.Owner, map.Grid.Comp, coords, map.Tile.Tile);
        var uid = SEntMan.SpawnEntity(prototype, coords);
        if (degrees != 0)
            Server.System<SharedTransformSystem>().SetLocalRotation(uid, Angle.FromDegrees(degrees));
        return uid;
    }

    protected EntityUid Crawler(EntityUid entry)
    {
        var user = SEntMan.SpawnEntity("MobHuman", SEntMan.GetComponent<TransformComponent>(entry).Coordinates);
        SEntMan.EnsureComponent<VentCrawlerComponent>(user);
        return user;
    }

    protected EntityUid Enter(EntityUid entry, EntityUid user)
    {
        Server.System<VentCrawableSystem>().TryEnter(entry, user);
        return SEntMan.GetComponent<BeingVentCrawComponent>(user).Holder;
    }

    protected void Move(EntityUid holder, Direction direction, bool pressed = true)
    {
        var input = SEntMan.GetComponent<InputMoverComponent>(holder);
        Server.System<SharedMoverController>().SetVelocityDirection((holder, input), direction, 0, pressed);
    }

    protected VentCrawHolderComponent Holder(EntityUid uid) => SEntMan.GetComponent<VentCrawHolderComponent>(uid);
}
