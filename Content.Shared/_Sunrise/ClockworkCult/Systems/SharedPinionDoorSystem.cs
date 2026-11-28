using Content.Shared._Sunrise.ClockworkCult.Components;
using Content.Shared.Doors;
using Content.Shared.NPC.Prototypes;
using Content.Shared.NPC.Systems;
using Robust.Shared.Prototypes;

namespace Content.Shared._Sunrise.ClockworkCult.Systems;

/// <summary>
/// Shared base system for clockwork pinion airlocks that blocks door opening/closing for non-cultists
/// on both client (preventing predicted open animations) and server.
/// </summary>
public abstract partial class SharedPinionDoorSystem : EntitySystem
{
    [Dependency] private NpcFactionSystem _faction = default!;

    [Dependency] private EntityQuery<ClockworkCultistComponent> _cultistQuery = default!;
    [Dependency] private EntityQuery<CogscarabComponent> _scarabQuery = default!;

    private static readonly ProtoId<NpcFactionPrototype> ClockworkFaction = "ClockworkCult";

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<PinionDoorComponent, BeforeDoorOpenedEvent>(OnBeforeDoorOpened);
        SubscribeLocalEvent<PinionDoorComponent, BeforeDoorClosedEvent>(OnBeforeDoorClosed);
    }

    private void OnBeforeDoorOpened(Entity<PinionDoorComponent> ent, ref BeforeDoorOpenedEvent args)
    {
        if (!args.User.HasValue || IsClockworkMember(args.User.Value))
            return;

        args.Cancel();
    }

    private void OnBeforeDoorClosed(Entity<PinionDoorComponent> ent, ref BeforeDoorClosedEvent args)
    {
        if (!args.User.HasValue || IsClockworkMember(args.User.Value))
            return;

        args.Cancel();
    }

    /// <summary>
    /// Returns whether the user belongs to the clockwork cult (cultist, cogscarab, or faction member).
    /// </summary>
    public bool IsClockworkMember(EntityUid user)
    {
        return _cultistQuery.HasComponent(user)
            || _scarabQuery.HasComponent(user)
            || _faction.IsMember(user, ClockworkFaction);
    }

}
