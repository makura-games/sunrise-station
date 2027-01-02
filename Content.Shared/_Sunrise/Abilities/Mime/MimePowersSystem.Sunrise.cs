using System.Numerics;
using Content.Shared._Sunrise.Combat.MartialArts.Prototypes;
using Content.Shared._Sunrise.Combat.MartialArts.Systems;
using Content.Shared.Physics;
using Robust.Shared.Map;

// ReSharper disable once CheckNamespace
namespace Content.Shared.Abilities.Mime;

public sealed partial class MimePowersSystem
{
    // Второй том расширяет обычную стену, сохраняя проверку обета и общий откат.
    [Dependency] private SharedMartialPrototypeSystem _martial = default!;

    private void TryExtendMimeWall(Entity<MimePowersComponent> ent, EntityCoordinates center, Vector2 facing)
    {
        if (!_martial.HasAbility(ent.Owner, MartialAbility.MimeWall))
            return;

        var side = MathF.Abs(facing.X) > MathF.Abs(facing.Y) ? Vector2.UnitY : Vector2.UnitX;
        TrySpawnWallSection(ent, center.Offset(side));
        TrySpawnWallSection(ent, center.Offset(-side));
    }

    private void TrySpawnWallSection(Entity<MimePowersComponent> ent, EntityCoordinates position)
    {
        var tile = _turf.GetTileRef(position);
        if (tile != null && !_turf.IsTileBlocked(tile.Value, CollisionGroup.Impassable | CollisionGroup.Opaque))
            PredictedSpawnAtPosition(ent.Comp.WallPrototype, _turf.GetTileCenter(tile.Value));
    }
}
