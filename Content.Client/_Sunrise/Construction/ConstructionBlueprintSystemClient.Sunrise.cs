using Content.Client.Construction;
using Content.Shared._Sunrise.Construction;
using Content.Shared.Construction.Prototypes;
using Content.Shared.Interaction.Events;
using Content.Shared.Popups;
using Robust.Client.Player;
using Robust.Shared.Localization;
using Robust.Shared.Map; 
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Client._Sunrise.Construction;

/// <summary>
/// Клиентская система сканирования и проецирования призраков строительства по инженерному чертежу.
/// </summary>
public sealed partial class ConstructionBlueprintSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private ConstructionSystem _construction = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    [SubscribeLocalEvent]
    private void OnUseInHand(Entity<ConstructionBlueprintComponent> ent, ref UseInHandEvent args)
    {
        if (args.Handled || !_timing.IsFirstTimePredicted)
            return;

        if (_player.LocalEntity is not { } user || args.User != user)
            return;

        args.Handled = true;

        if (ent.Comp.Entries.Count == 0)
            TryScanAndSave(ent, user);
        else
            TryDeploy(ent, user);
    }

    /// <summary>
    /// Проверяет, может ли игрок взаимодействовать с чертежом на текущей сетке станции.
    /// </summary>
    /// <returns>Возвращает true, если игрок находится на сетке станции.</returns>
    public bool CanUseBlueprint(EntityUid user, out EntityUid gridUid)
    {
        gridUid = default;
        if (Transform(user).GridUid is not { } grid)
            return false;

        gridUid = grid;
        return true;
    }

    /// <summary>
    /// Сканирует призраки строительства в радиусе <see cref="ConstructionBlueprintComponent.ScanRadius"/> и отправляет их на сервер.
    /// </summary>
    /// <returns>Возвращает true, если найден хотя бы один призрак для отправки.</returns>
    public bool TryScanAndSave(Entity<ConstructionBlueprintComponent> ent, EntityUid user)
    {
        if (!CanUseBlueprint(user, out var gridUid))
            return false;

        var entries = new List<BlueprintGhostEntry>();
        var userMapPos = _transform.GetMapCoordinates(Transform(user));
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

            entries.Add(new BlueprintGhostEntry
            {
                Prototype = ghostComp.Prototype.ID,
                Position = ghostXform.LocalPosition,
                Direction = ghostXform.LocalRotation.GetCardinalDir()
            });
        }

        if (entries.Count == 0)
        {
            _popup.PopupEntity(Loc.GetString("construction-blueprint-empty-scan"), user, user);
            return false;
        }

        RaiseNetworkEvent(new SaveBlueprintGhostsEvent(GetNetEntity(ent), entries));
        return true;
    }

    /// <summary>
    /// Проецирует все сохранённые в чертеже призраки строительства на текущую сетку станции.
    /// </summary>
    /// <returns>Возвращает true, если проекция выполнена.</returns>
    public bool TryDeploy(Entity<ConstructionBlueprintComponent> ent, EntityUid user)
    {
        if (!CanUseBlueprint(user, out var gridUid))
            return false;

        var spawned = 0;
        foreach (var entry in ent.Comp.Entries)
        {
            if (!_proto.TryIndex<ConstructionPrototype>(entry.Prototype, out var proto))
                continue;

            var coords = new EntityCoordinates(gridUid, entry.Position);
            if (_construction.TrySpawnGhost(proto, coords, entry.Direction, out _))
                spawned++;
        }

        _popup.PopupEntity(
            Loc.GetString("construction-blueprint-deployed", ("count", spawned)),
            user,
            user);

        return true;
    }
}
