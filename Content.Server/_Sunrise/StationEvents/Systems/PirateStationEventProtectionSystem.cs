using System.Linq;
using Content.Shared._Sunrise.Pirate;
using Content.Shared.Station.Components;
using Content.Shared.Tag;
using Robust.Shared.Prototypes;

namespace Content.Server._Sunrise.StationEvents.Systems;

/// <summary>
/// Помечает бухту как NonStation и проверяет пригодность грида для станционного спавна.
/// </summary>
public sealed partial class PirateStationEventProtectionSystem : EntitySystem
{
    [Dependency] private TagSystem _tag = default!;
    private static readonly ProtoId<TagPrototype> NonStation = "SunriseNonStation";

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<PirateBaseComponent, ComponentStartup>(OnPirateBaseStartup);
    }

    private void OnPirateBaseStartup(Entity<PirateBaseComponent> ent, ref ComponentStartup args)
    {
        _tag.AddTag(ent.Owner, NonStation);
    }

    /// <summary>
    /// Проверяет тег грида либо отсутствие станционных гридов у отдельной станции бухты.
    /// </summary>
    public bool IsProtected(EntityUid? uid)
    {
        if (uid == null)
            return false;

        if (_tag.HasTag(uid.Value, NonStation))
            return true;

        if (TryComp<StationDataComponent>(uid, out var station))
            return station.Grids.Count > 0 && station.Grids.All(grid => _tag.HasTag(grid, NonStation));

        if (!TryComp<TransformComponent>(uid, out var xform))
            return false;

        return xform.GridUid is { } grid && _tag.HasTag(grid, NonStation);
    }
}
