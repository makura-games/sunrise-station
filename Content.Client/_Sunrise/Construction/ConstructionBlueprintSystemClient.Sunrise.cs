using System.Numerics;
using Content.Client.Construction;
using Content.Shared._Sunrise.Construction;
using Content.Shared.Construction.Prototypes;
using Content.Shared.Interaction.Events;
using Content.Shared.Popups;
using Robust.Client.Player;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Client._Sunrise.Construction;

/// <summary>
/// Клиентская система сканирования и развёртывания призраков строительства по инженерному чертежу.
/// </summary>
public sealed partial class ConstructionBlueprintSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private ConstructionSystem _construction = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<ConstructionBlueprintComponent, UseInHandEvent>(OnUseInHand);
    }

    private void OnUseInHand(Entity<ConstructionBlueprintComponent> ent, ref UseInHandEvent args)
    {
        if (args.Handled || !_timing.IsFirstTimePredicted)
            return;

        if (_player.LocalEntity is not { } user || args.User != user)
            return;

        args.Handled = true;

        var userXform = Transform(user);
        if (userXform.GridUid is not { } gridUid)
            return;

        var originTile = new Vector2i(
            (int)MathF.Floor(userXform.LocalPosition.X),
            (int)MathF.Floor(userXform.LocalPosition.Y));

        if (ent.Comp.Entries.Count == 0)
        {
            var entries = new List<BlueprintGhostEntry>();
            var userMapPos = _transform.GetMapCoordinates(userXform);
            var query = EntityQueryEnumerator<ConstructionGhostComponent, TransformComponent>();

            while (query.MoveNext(out _, out var ghostComp, out var ghostXform))
            {
                if (entries.Count >= ent.Comp.MaxEntries)
                    break;

                if (ghostComp.Prototype == null || ghostXform.GridUid != gridUid)
                    continue;

                var ghostMapPos = _transform.GetMapCoordinates(ghostXform);
                if (ghostMapPos.MapId != userMapPos.MapId ||
                    (ghostMapPos.Position - userMapPos.Position).Length() > ent.Comp.ScanRadius)
                    continue;

                var ghostTile = new Vector2i(
                    (int)MathF.Floor(ghostXform.LocalPosition.X),
                    (int)MathF.Floor(ghostXform.LocalPosition.Y));

                entries.Add(new BlueprintGhostEntry
                {
                    Prototype = ghostComp.Prototype.ID,
                    Offset = ghostTile,
                    Direction = ghostXform.LocalRotation.GetCardinalDir()
                });
            }

            if (entries.Count == 0)
            {
                _popup.PopupEntity(Loc.GetString("construction-blueprint-empty-scan"), user, user);

                return;
            }

            RaiseNetworkEvent(new SaveBlueprintGhostsEvent(GetNetEntity(ent), entries));
            return;
        }

        var spawned = 0;
        foreach (var entry in ent.Comp.Entries)
        {
            if (!_proto.TryIndex<ConstructionPrototype>(entry.Prototype, out var proto))
                continue;

            var targetTile = originTile + entry.Offset;
            var coords = new EntityCoordinates(gridUid, new Vector2(entry.Offset.X + 0.5f, entry.Offset.Y + 0.5f));

            if (_construction.TrySpawnGhost(proto, coords, entry.Direction, out _))
                spawned++;
        }

        _popup.PopupEntity(
            Loc.GetString("construction-blueprint-deployed", ("count", spawned)),
            user,
            user);
    }
}
