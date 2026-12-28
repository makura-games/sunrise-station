using Content.Shared.Doors;
using Content.Shared.Doors.Components;
using Content.Shared.NPC.Systems;
using Content.Shared.Whitelist;

namespace Content.Shared._Sunrise.Doors;

/// <summary>Проверяет право пользователя открыть или закрыть культовую дверь по спискам допуска и фракциям.</summary>
public abstract partial class SharedCultDoorSystem : EntitySystem
{
    [Dependency] private EntityWhitelistSystem _whitelist = default!;
    [Dependency] private NpcFactionSystem _factions = default!;
    [Dependency] private EntityQuery<DoorComponent> _cultDoorQuery = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<CultDoorComponent, BeforeDoorOpenedEvent>(OnBeforeDoorOpened);
        SubscribeLocalEvent<CultDoorComponent, BeforeDoorClosedEvent>(OnBeforeDoorClosed);
    }

    private void OnBeforeDoorOpened(Entity<CultDoorComponent> ent, ref BeforeDoorOpenedEvent args)
    {
        if (!IsAllowed((ent.Owner, ent.Comp), args.User))
            args.Cancel();
    }

    private void OnBeforeDoorClosed(Entity<CultDoorComponent> ent, ref BeforeDoorClosedEvent args)
    {
        // Завершение закрытия проверяется без инициатора, в том числе у потайных стен.
        if (args.Partial && args.User == null)
            return;

        if (!IsAllowed((ent.Owner, ent.Comp), args.User))
            args.Cancel();
    }

    /// <summary>Проверяет допуск пользователя с учётом состояния двери и настроек операций без пользователя.</summary>
    public bool IsAllowed(Entity<CultDoorComponent?> ent, EntityUid? user)
    {
        if (!Resolve(ent, ref ent.Comp))
            return false;

        if (ent.Comp.AllowWhenOpen && _cultDoorQuery.TryComp(ent, out var door) && door.State == DoorState.Open)
            return true;

        if (user is not { } uid)
            return ent.Comp.AllowWithoutUser;

        if (ent.Comp.Whitelist is { } whitelist && _whitelist.IsValid(whitelist, uid))
            return true;

        foreach (var faction in ent.Comp.AllowedFactions)
        {
            if (_factions.IsMember(uid, faction))
                return true;
        }

        return false;
    }
}
